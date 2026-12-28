using System.Text.Json.Serialization;
using RemedyOs.Core;
using RemedyOs.Recovery;

namespace RemedyOs.Management;

public enum ItemKind { Service, Task, Startup, Feature, Provisioned, Dns, PageFile, RegistryValue, RegistryKey, PowerSetting, PowerPlan, ActivePlan, BootOption }

/// <summary>One thing in Windows that has a state: a service, a scheduled task, a registry value and so on.</summary>
public sealed record ItemId(ItemKind Kind, string Target)
{
    public bool Equals(ItemId? other) => other is not null && Kind == other.Kind && string.Equals(Target, other.Target, StringComparison.OrdinalIgnoreCase);
    public override int GetHashCode() => HashCode.Combine(Kind, StringComparer.OrdinalIgnoreCase.GetHashCode(Target));
    public override string ToString() => $"{Kind}:{Target}";
}

/// <summary>What a person would call it, instead of where Windows keeps it.</summary>
public static class ItemNames
{
    /// <summary>"RtkAudUService" for "machine\RtkAudUService". Registry entries keep their whole path, because whoever changed one has seen that path.</summary>
    public static string Of(ItemId id)
    {
        var parts = id.Target.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return id.Target;
        return id.Kind switch
        {
            ItemKind.Startup when parts[0] == "app" => Family(parts[1]),
            ItemKind.Startup when parts[0].StartsWith("folder", StringComparison.Ordinal) => Path.GetFileNameWithoutExtension(parts[^1]),
            ItemKind.Startup or ItemKind.Task => parts[^1],
            _ => id.Target,
        };
    }

    /// <summary>"SpotifyMusic" for "SpotifyAB.SpotifyMusic_zpdnekdrzrea0".</summary>
    private static string Family(string family) => family.Split('_')[0] is var name && name.IndexOf('.') is > 0 and var dot && dot < name.Length - 1 ? name[(dot + 1)..] : name;
}

/// <param name="Value">The wanted state as text. Null means it should not exist.</param>
public sealed record ItemChange(ItemKind Kind, string Target, string? Value, string Label)
{
    /// <summary>What it was when the user looked at it. When it is something else by now, nothing is written. Null means that it does not matter.</summary>
    public ExpectedState? Expected { get; init; }
    [JsonIgnore] public ItemId Id => new(Kind, Target);
}

/// <param name="Value">Null when it did not exist.</param>
public sealed record ExpectedState(string? Value)
{
    public const string Outdated = "Left alone, because something else changed it after you reviewed it";
    public static string Explain(string was, string now) => $"{Outdated}: it was {was}, and now it is {now}.";
}

public enum WriteResult { Done, AfterRestart }

/// <summary>Reads and writes one kind of thing. Everything else (originals, checking, undo) is the engine's job.</summary>
public interface IItemHandler
{
    SettingScope ScopeOf(string target);
    /// <summary>The state Windows has now, or null when it does not exist.</summary>
    string? Read(string target);
    /// <summary>Why this change is not allowed or not valid, or null when it is fine. Checked again by the elevated helper.</summary>
    string? Refuse(string target, string? value);
    WriteResult Write(string target, string? value);
    /// <summary>True when the thing that held this setting no longer exists, for example a deleted power plan. There is nothing to put back then.</summary>
    bool IsGone(string target) => false;
    /// <summary>False when reading without administrator rights only shows how it was when Windows started.</summary>
    bool IsExact => true;
}

/// <summary>Reads Windows but keeps every write in memory. Used by the sandbox and by tests.</summary>
public sealed class OverlayHandler(IItemHandler inner) : IItemHandler
{
    private readonly Dictionary<string, string?> _written = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string?> Written => _written;
    public SettingScope ScopeOf(string target) => inner.ScopeOf(target);
    public string? Read(string target) => _written.TryGetValue(target, out var value) ? value : inner.Read(target);
    public string? Refuse(string target, string? value) => inner.Refuse(target, value);
    public WriteResult Write(string target, string? value) { _written[target] = value; return WriteResult.Done; }
    public bool IsGone(string target) => inner.IsGone(target);
    public bool IsExact => inner.IsExact;
}

/// <summary>Something RemedyOs changed and can put back.</summary>
/// <param name="Written">What RemedyOs wrote last. Null for records from version 3.</param>
public sealed record ChangedItem(ItemId Id, string Label, string? Original, string? Current, SettingScope Scope, DateTimeOffset Since, WrittenState? Written = null, bool IsExact = true)
{
    /// <summary>Something else changed it after RemedyOs did. Putting the original back would overwrite that.</summary>
    public bool IsDrifted => IsExact && Written is { } w && Current != w.Value && Current != Original;
}

/// <summary>
/// Changes services, tasks, startup apps, DNS, registry values and so on, one at a time: check that it is allowed,
/// save the original, write, read back, and put it back when anything goes wrong.
/// </summary>
public sealed class ItemEngine(IReadOnlyDictionary<ItemKind, IItemHandler> handlers, StateStore machineState, StateStore userState, IChangeLock changeLock, TimeProvider clock)
{
    public const string ActionApply = "Change", ActionRestore = "Restore item", AfterRestart = "Finishes after a restart";
    public const int MaxBatch = 400;   // every result must fit in the history, where the app reads it back

    private IItemHandler Handler(ItemKind kind) => handlers.TryGetValue(kind, out var h) ? h : throw new NotSupportedException($"{kind} cannot be changed by this version.");
    private StateStore Store(SettingScope scope) => scope == SettingScope.Machine ? machineState : userState;

    public SettingScope ScopeOf(ItemChange change) => Handler(change.Kind).ScopeOf(change.Target);
    public string? Read(ItemId id) => Handler(id.Kind).Read(id.Target);
    /// <summary>Corrects a state that was read as part of a whole list, which knows nothing of what the sandbox "wrote".</summary>
    public string Current(ItemKind kind, string target, string listed) =>
        Handler(kind) is OverlayHandler overlay && overlay.Written.TryGetValue(target, out var written) ? written ?? listed : listed;

    public string? Refuse(ItemChange change) => Handler(change.Kind).Refuse(change.Target, change.Value);

    public static string Show(string? value) => value is null ? "not there" : value.Length == 0 ? "(empty)" : value.Length > 120 ? value[..117] + "..." : value;

    /// <summary>Everything that still differs from its original because of RemedyOs.</summary>
    public IReadOnlyList<ChangedItem> Changed()
    {
        var list = new List<ChangedItem>();
        foreach (var scope in new[] { SettingScope.User, SettingScope.Machine })
            foreach (var item in Store(scope).View().Items)
            {
                if (!IsMine(item, scope, out var kind)) continue;
                string? now;
                try { now = Read(new(kind, item.Target)); } catch (Exception e) when (e is not OutOfMemoryException) { now = "cannot be read"; }
                if (Handler(kind).IsGone(item.Target)) now = "no longer there";
                list.Add(new(new(kind, item.Target), item.Label, item.Original, now, scope, item.Captured, item.Written, Handler(kind).IsExact));
            }
        return list;
    }

    /// <summary>Applies the changes that belong to one scope. Others are ignored, so both scopes can get the same list.</summary>
    public IReadOnlyList<TweakOutcome> Apply(IReadOnlyList<ItemChange> changes, SettingScope scope)
    {
        var mine = changes.Where(c => ScopeOf(c) == scope).ToList();
        if (mine.Count == 0) return [];
        if (mine.Count > MaxBatch) throw new InvalidOperationException($"{mine.Count} changes at once are too many. The limit is {MaxBatch}.");
        using var held = changeLock.Take();
        var store = Store(scope);
        var state = store.Load();
        return [.. mine.Select(c => ApplyOne(c, store, state, ActionApply))];
    }

    /// <param name="ids">Null restores everything of this scope.</param>
    public IReadOnlyList<TweakOutcome> Restore(IReadOnlyCollection<ItemId>? ids, SettingScope scope)
    {
        using var held = changeLock.Take();
        var store = Store(scope);
        var state = store.Load();
        var work = state.Items.Where(i => IsMine(i, scope, out var kind) && (ids is null || ids.Contains(new ItemId(kind, i.Target)))).ToList();
        // Newest first: a value goes back before the key it was made in is removed
        work.Reverse();
        return [.. work.Select(i => ApplyOne(new(Enum.Parse<ItemKind>(i.Kind), i.Target, i.Original, i.Label), store, state, ActionRestore))];
    }

    /// <summary>
    /// False for kinds this version does not know, and for things that do not belong to this record. Any program of the
    /// user can write the per-user record, so it must not be able to steer a machine-wide change.
    /// </summary>
    private bool IsMine(ItemOriginal item, SettingScope scope, out ItemKind kind)
    {
        try { return Enum.TryParse(item.Kind, out kind) && handlers.TryGetValue(kind, out var handler) && handler.ScopeOf(item.Target) == scope; }
        catch (FormatException) { kind = default; return false; }
    }

    // ---------- Originals from a recovery file ----------

    /// <summary>The originals of a recovery file that this record does not have yet, and that differ from Windows now.</summary>
    /// <param name="left">How many cannot be used: protected, unknown, or for something that is not on this PC.</param>
    public IReadOnlyList<ItemOriginal> FindMissing(IEnumerable<ItemOriginal> originals, SettingScope scope, out int left)
    {
        var state = Store(scope).View();
        var list = new List<ItemOriginal>();
        left = 0;
        foreach (var item in originals)
        {
            if (!IsMine(item, scope, out var kind)) { left++; continue; }
            if (state.Items.Exists(i => IsSame(i, item.Kind, item.Target)) || HeldByTweak(state, kind, item.Target) is not null) continue;
            string? now;
            try { if (Handler(kind).Refuse(item.Target, item.Original) is not null) { left++; continue; } now = Handler(kind).Read(item.Target); }
            catch (Exception e) when (e is not OutOfMemoryException) { left++; continue; }
            if (now != item.Original) list.Add(item);
        }
        return list;
    }

    /// <summary>Takes originals over from a recovery file. Changes nothing in Windows, and never replaces an original.</summary>
    public int TakeOver(IEnumerable<ItemOriginal> originals, SettingScope scope)
    {
        using var held = changeLock.Take();
        var state = Store(scope).Load();
        var missing = FindMissing(originals, scope, out _);
        state.Items.AddRange(missing);
        if (missing.Count > 0) Store(scope).Save(state);
        return missing.Count;
    }

    private static bool IsSame(ItemOriginal item, string kind, string target) => item.Kind == kind && string.Equals(item.Target, target, StringComparison.OrdinalIgnoreCase);

    /// <summary>The original a tweak already holds for the same registry value. A value has one original, or undoing both would end at the wrong one.</summary>
    private static BaselineEntry? HeldByTweak(StateDocument state, ItemKind kind, string target) => kind == ItemKind.RegistryValue ? state.FindBaseline(RegFile.ParseTarget(target)) : null;

    private TweakOutcome ApplyOne(ItemChange change, StateStore store, StateDocument state, string action)
    {
        var id = change.Id.ToString();
        var handler = Handler(change.Kind);
        bool IsThis(ItemOriginal i) => IsSame(i, change.Kind.ToString(), change.Target);
        if (action == ActionRestore && handler.IsGone(change.Target))
        {
            state.Items.RemoveAll(IsThis);
            return Finish(OutcomeKind.AlreadyFine, "It no longer exists, so there is nothing to put back.");
        }
        if (handler.Refuse(change.Target, change.Value) is { } why) return Finish(OutcomeKind.Failed, why);

        string? before = null;
        bool wrote = false, added = false;
        var byTweak = HeldByTweak(state, change.Kind, change.Target);
        try
        {
            before = handler.Read(change.Target);
            if (before == change.Value)
            {
                state.Items.RemoveAll(i => IsThis(i) && i.Original == change.Value);
                return Finish(OutcomeKind.AlreadyFine, "Windows already has this state.");
            }
            if (change.Expected is { } expected && before != expected.Value) return Finish(OutcomeKind.Skipped, ExpectedState.Explain(Show(expected.Value), Show(before)));
            if (byTweak is not null)
            {
                // The tweak looks after one part of the text only. From now on the whole value goes back
                if (byTweak.MergePattern is not null) state.Baseline[state.Baseline.IndexOf(byTweak)] = byTweak with { MergePattern = null };
            }
            else if (!state.Items.Exists(IsThis))
            {
                state.Items.Add(new() { Kind = change.Kind.ToString(), Target = change.Target, Label = change.Label, Original = before, Captured = clock.GetUtcNow() });
                added = true;
            }
            store.Save(state);   // the original reaches the disk before the first write
            wrote = true;
            var result = handler.Write(change.Target, change.Value);
            if (result == WriteResult.Done && handler.Read(change.Target) is var now && now != change.Value)
                throw new InvalidOperationException($"Windows did not keep the change: it is {Show(now)}, not {Show(change.Value)}.");
            state.Items.RemoveAll(i => IsThis(i) && i.Original == change.Value);
            if (state.Items.FindIndex(IsThis) is var at and >= 0) state.Items[at] = state.Items[at] with { Written = new(change.Value) };
            return Finish(OutcomeKind.Changed, $"{Show(before)} → {Show(change.Value)}{(result == WriteResult.AfterRestart ? $". {AfterRestart}" : "")}");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            var back = true;
            if (wrote)
                try { if (handler.Read(change.Target) != before) handler.Write(change.Target, before); }
                catch (Exception again) when (again is not OutOfMemoryException) { back = false; }
            if (added && back) state.Items.RemoveAll(IsThis);
            if (back && byTweak is { MergePattern: not null } && state.FindBaseline(byTweak.Address) is { } whole) state.Baseline[state.Baseline.IndexOf(whole)] = byTweak;
            return Finish(OutcomeKind.Failed, e.Message + (!wrote ? "" : back ? " It was put back." : " Putting it back failed too; use Recovery."));
        }

        TweakOutcome Finish(OutcomeKind kind, string detail)
        {
            var text = $"{change.Label}: {detail}";
            state.Log(clock.GetUtcNow(), action, id, kind is OutcomeKind.Changed or OutcomeKind.AlreadyFine, text);
            store.Save(state);
            return new(id, kind, text);
        }
    }
}
