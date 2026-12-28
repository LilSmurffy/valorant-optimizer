using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;

namespace RemedyOs.Optimization.Cleanup;

public enum JournalState { Planned, Started, Finished }

/// <param name="Result">Null until it is finished.</param>
public sealed record JournalStep(BatchStep Step, JournalState State, StepResult? Result);

/// <summary>What happened to a step that was cut off, going by what Windows says now.</summary>
public enum FoundState { Done, NotDone, SomethingElse, Unknown }

public sealed record FoundStep(BatchStep Step, FoundState State, string Text);

/// <summary>
/// Notes every step on the disk before it begins and after it ended. When the PC or RemedyOs stops in between, the next start
/// knows what was approved, and looks at Windows to see what became of it. It never repeats anything by itself.
/// </summary>
public sealed class CleanupJournal(string folder)
{
    private sealed record Document(int Schema, string Group, DateTimeOffset Started, List<JournalStep> Steps);

    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() }, WriteIndented = true };
    private readonly string _file = Path.Combine(folder, "cleanup-journal.json"), _busy = Path.Combine(folder, "cleanup-journal.lock");
    private readonly Lock _gate = new();
    private Document? _open;
    private FileStream? _held;

    public void Begin(string group, IReadOnlyList<BatchStep> steps)
    {
        lock (_gate)
        {
            _held = Hold() ?? throw new InvalidOperationException("Another RemedyOS window is making changes. Wait until it is finished.");
            _open = new(1, group, DateTimeOffset.UtcNow, [.. steps.Select(s => new JournalStep(s, JournalState.Planned, null))]);
            Save();
        }
    }

    /// <summary>Windows lets go of the file by itself when a program ends in any way, so it can never stay locked.</summary>
    private FileStream? Hold()
    {
        Directory.CreateDirectory(folder);
        try { return new(_busy, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public void Note(StepMessage message)
    {
        lock (_gate)
        {
            if (_open?.Steps.FindIndex(s => s.Step.Id == message.Id) is not (>= 0 and var at)) return;
            _open.Steps[at] = _open.Steps[at] with { State = message.Result is null ? JournalState.Started : JournalState.Finished, Result = message.Result };
            Save();
        }
    }

    /// <summary>Everything has a result, or the user has seen what is left. The history keeps what was done.</summary>
    public void Close() { lock (_gate) { _open = null; File.Delete(_file); _held?.Dispose(); _held = null; } }

    private void Save() => WholeFile.Write(_file, JsonSerializer.Serialize(_open, Json));

    /// <summary>A batch that was cut off, or null. A file that cannot be read counts as none, because the saved originals are elsewhere and still there.</summary>
    public UnfinishedBatch? FindUnfinished()
    {
        lock (_gate)
        {
            if (_open is not null || !File.Exists(_file)) return null;
            using (var held = Hold()) if (held is null) return null;   // another window is still at it
            try { return WholeFile.Read(_file) is { } text && JsonSerializer.Deserialize<Document>(text, Json) is { Schema: 1 } d ? new(d.Group, d.Started, d.Steps) : null; }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
        }
    }
}

public sealed record UnfinishedBatch(string Group, DateTimeOffset Started, IReadOnlyList<JournalStep> Steps)
{
    /// <summary>Looks at Windows, and notes removals that happened but were not written down. Changes no setting.</summary>
    public IReadOnlyList<FoundStep> Reconcile(RemedyOsSystem system, SystemContext context)
    {
        var audit = system.Engine.Audit(context).ToDictionary(t => t.Id);
        IReadOnlyList<AppEntry>? apps = null;
        return [.. Steps.Select(s =>
        {
            var step = s.Step;
            try
            {
                if (step.App is { } family)
                {
                    if ((apps ??= system.Manage.Apps.List()).Any(a => a.FamilyName.Equals(family, StringComparison.OrdinalIgnoreCase))) return new FoundStep(step, FoundState.NotDone, "It is still installed.");
                    if (s.State != JournalState.Planned) system.Manage.Apps.NoteRemoved(family, step.Label);
                    return new(step, FoundState.Done, "It was uninstalled.");
                }
                if (step.Tweak is { } id)
                    return audit.GetValueOrDefault(id)?.Condition is TweakCondition.Applied or TweakCondition.AlreadySet ? new(step, FoundState.Done, "The setting is changed.") : new(step, FoundState.NotDone, "The setting is as it was, or only partly changed.");
                if (step.Item is not { } item) return new(step, FoundState.Unknown, "It is not known.");
                var now = system.Manage.Items.Read(item.Id);
                return now == item.Value ? new(step, FoundState.Done, $"It is {ItemEngine.Show(now)}, as approved.")
                    : item.Expected is { } was && now == was.Value ? new(step, FoundState.NotDone, $"It is still {ItemEngine.Show(now)}.") : new(step, FoundState.SomethingElse, $"It is {ItemEngine.Show(now)} now. Something else changed it.");
            }
            catch (Exception e) when (e is not OutOfMemoryException) { return new(step, FoundState.Unknown, $"Windows did not answer: {e.Message}"); }
        })];
    }
}
