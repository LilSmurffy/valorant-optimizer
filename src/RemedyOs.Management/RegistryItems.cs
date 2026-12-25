using System.Globalization;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.Management;

/// <summary>Why a place in the registry may only be looked at.</summary>
public static class RegistryRules
{
    private static readonly (string Fragment, string Area)[] Rules =
    [
        (@"\software\remedyos\", "RemedyOs's own saved originals"), (@"\software\valorantoptimizer\", "the saved originals of Valorant Optimizer"),
        (@"hklm\sam\", "Windows accounts"), (@"hklm\security\", "Windows accounts"), (@"hklm\bcd00000000\", "the Windows boot settings"),
        (@"hklm\system\setup\", "Windows setup"), (@"\appxallusersstore\", "Windows servicing"), (@"\windows nt\currentversion\winlogon\", "Windows sign-in"),
    ];

    public static string? FindProtected(RegistryAddress address)
    {
        var path = address.Path.ToLowerInvariant() + @"\";
        return Rules.FirstOrDefault(r => path.Contains(r.Fragment, StringComparison.Ordinal)).Area ?? ProtectedSettings.Find(address);
    }
}

/// <summary>One registry value. Target "HKCU\Key\\Name", state "DWord|1".</summary>
public sealed class RegistryValueHandler(IRegistry registry) : IItemHandler
{
    // Nonsense counts as the user's own and is then refused
    public SettingScope ScopeOf(string target) => target.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase) ? SettingScope.Machine : SettingScope.User;
    public string? Read(string target) => RegFile.EncodeState(registry.Read(RegFile.ParseTarget(target)));

    public string? Refuse(string target, string? value)
    {
        try
        {
            var address = RegFile.ParseTarget(target);
            RegFile.DecodeState(value);
            return RegistryRules.FindProtected(address) is { } area ? $"RemedyOs does not change this: it belongs to {area}." : null;
        }
        catch (Exception e) when (e is FormatException or OverflowException or NotSupportedException or System.Text.Json.JsonException) { return "This is not a registry value RemedyOs can write."; }
    }

    public WriteResult Write(string target, string? value)
    {
        var address = RegFile.ParseTarget(target);
        if (RegFile.DecodeState(value) is { } data) registry.Write(address, data); else registry.Delete(address);
        return WriteResult.Done;
    }
}

/// <summary>A registry key. It can be made, and removed again while it is empty. Never deletes a key with something in it.</summary>
public sealed class RegistryKeyHandler : IItemHandler
{
    public const string Present = "Present";

    public SettingScope ScopeOf(string target) => target.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase) ? SettingScope.Machine : SettingScope.User;

    public string? Read(string target)
    {
        var address = RegistryAddress.Parse(target, "");
        using var hive = RegistryBrowser.Open(address.Scope);
        using var key = hive.OpenSubKey(address.Key);
        return key is null ? null : Present;
    }

    public string? Refuse(string target, string? value)
    {
        try
        {
            var address = RegistryAddress.Parse(target, "");
            if (value is not (null or Present)) return "This is not a state of a key.";
            if (address.Key.Contains(@"\\", StringComparison.Ordinal) || address.Key.Split('\\').Any(p => p.Length is 0 or > 255)) return "This is not a valid key name.";
            if (!address.Key.Contains('\\')) return "RemedyOs does not make or remove keys at the top level.";
            return RegistryRules.FindProtected(address) is { } area ? $"RemedyOs does not change this: it belongs to {area}." : null;
        }
        catch (FormatException e) { return e.Message; }
    }

    public WriteResult Write(string target, string? value)
    {
        var address = RegistryAddress.Parse(target, "");
        using var hive = RegistryBrowser.Open(address.Scope);
        if (value is not null) { hive.CreateSubKey(address.Key).Dispose(); return WriteResult.Done; }
        using (var key = hive.OpenSubKey(address.Key))
            if (key is not null && (key.SubKeyCount > 0 || key.ValueCount > 0)) throw new InvalidOperationException("The key is not empty, so it was kept.");
        hive.DeleteSubKey(address.Key, throwOnMissingSubKey: false);
        return WriteResult.Done;
    }
}

public sealed record RegistryEntry(RegistryAddress Address, RegistryData? Data, string Type, string Text)
{
    public string Name => Address.ValueName.Length == 0 ? "(Default)" : Address.ValueName;
    /// <summary>False for rare types that cannot be saved and put back exactly.</summary>
    public bool IsEditable => Data is not null;
}

public sealed record RegistryHit(string Path, string? ValueName, string Text);

/// <summary>Looks through the registry. In the sandbox it also shows what was "written" there.</summary>
public sealed class RegistryBrowser(OverlayRegistry? values, OverlayHandler? keys)
{
    public static readonly IReadOnlyList<string> Roots = ["HKCU", "HKLM"];

    internal static RegistryKey Open(SettingScope scope) => RegistryKey.OpenBaseKey(scope == SettingScope.Machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);

    private static RegistryKey? OpenKey(string path)
    {
        var parts = path.Split('\\', 2);
        using var hive = Open(parts[0] == "HKLM" ? SettingScope.Machine : SettingScope.User);
        return hive.OpenSubKey(parts.Length > 1 ? parts[1] : "");
    }

    /// <summary>Turns what people paste ("Computer\HKEY_CURRENT_USER\...") into a path of this browser, or null.</summary>
    public static string? Normalize(string text)
    {
        var path = text.Trim().Trim('"').TrimEnd('\\');
        if (path.StartsWith(@"Computer\", StringComparison.OrdinalIgnoreCase)) path = path[9..];
        var parts = path.Split('\\', 2);
        var root = parts[0].TrimEnd(':').ToUpperInvariant() switch { "HKCU" or "HKEY_CURRENT_USER" => "HKCU", "HKLM" or "HKEY_LOCAL_MACHINE" => "HKLM", _ => null };
        return root is null ? null : parts.Length > 1 && parts[1].Trim('\\').Length > 0 ? $@"{root}\{parts[1].Trim('\\')}" : root;
    }

    public bool Exists(string path) => keys?.Written.TryGetValue(path, out var state) == true ? state is not null : OpenKey(path) is { } key && Close(key);
    private static bool Close(RegistryKey key) { key.Dispose(); return true; }

    public IReadOnlyList<string> SubKeys(string path)
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var key = OpenKey(path)) foreach (var name in key?.GetSubKeyNames() ?? []) names.Add(name);
        foreach (var (written, state) in keys?.Written ?? new Dictionary<string, string?>())
            if (Child(written) is { } name) { if (state is null) names.Remove(name); else names.Add(name); }
        foreach (var address in values?.Written.Keys ?? [])
            if (values!.Written[address] is not null && Child(address.Path) is { } name) names.Add(name);
        return [.. names];

        string? Child(string full) => full.Length > path.Length + 1 && full.StartsWith(path + @"\", StringComparison.OrdinalIgnoreCase) ? full[(path.Length + 1)..].Split('\\')[0] : null;
    }

    public IReadOnlyList<RegistryEntry> Values(string path)
    {
        var list = new SortedDictionary<string, RegistryEntry>(StringComparer.OrdinalIgnoreCase);
        if (!path.Contains('\\')) return [];
        using (var key = OpenKey(path))
            foreach (var name in key?.GetValueNames() ?? [])
            {
                var address = RegistryAddress.Parse(path, name);
                RegistryValueKind kind;
                object? value;
                try { kind = key!.GetValueKind(name); value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames); }
                catch (IOException) { continue; }   // removed meanwhile
                var data = value is null || kind is RegistryValueKind.None or RegistryValueKind.Unknown ? null : new RegistryData(kind, value);
                list[name] = new(address, data, data is null ? "Other" : TypeName(kind), data is null ? "cannot be shown" : Describe(data));
            }
        foreach (var (address, data) in values?.Written ?? new Dictionary<RegistryAddress, RegistryData?>())
            if (string.Equals(address.Path, path, StringComparison.OrdinalIgnoreCase))
            {
                if (data is null) list.Remove(address.ValueName); else list[address.ValueName] = new(address, data, TypeName(data.Kind), Describe(data));
            }
        return [.. list.Values];
    }

    /// <summary>Looks in key names, value names and texts below one key. Stops at <paramref name="limit"/> results.</summary>
    public IEnumerable<RegistryHit> Search(string root, string text, int limit, IProgress<int>? progress, CancellationToken cancel)
    {
        var waiting = new Stack<string>([root]);
        int found = 0, seen = 0;
        while (waiting.TryPop(out var path))
        {
            cancel.ThrowIfCancellationRequested();
            if (++seen % 2000 == 0) progress?.Report(seen);
            IReadOnlyList<string> children;
            IReadOnlyList<RegistryEntry> entries;
            try { children = SubKeys(path); entries = Values(path); }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { continue; }
            foreach (var entry in entries)
                if (entry.Address.ValueName.Contains(text, StringComparison.OrdinalIgnoreCase) || (entry.Data?.Value is string or string[] && entry.Text.Contains(text, StringComparison.OrdinalIgnoreCase)))
                {
                    yield return new(path, entry.Address.ValueName, entry.Text);
                    if (++found >= limit) yield break;
                }
            foreach (var child in children)
                if (child.Contains(text, StringComparison.OrdinalIgnoreCase))
                {
                    yield return new($@"{path}\{child}", null, "Key");
                    if (++found >= limit) yield break;
                }
            for (var i = children.Count - 1; i >= 0; i--) waiting.Push($@"{path}\{children[i]}");
        }
    }

    /// <summary>All values below a key, for a .reg file. Values that cannot be read or written exactly are counted, not hidden.</summary>
    public (string Text, int Values, int Skipped) Export(string root, int limit = 50_000)
    {
        var values = new List<(RegistryAddress, RegistryData?)>();
        var skipped = 0;
        var waiting = new Stack<string>([root]);
        while (waiting.TryPop(out var path))
        {
            try
            {
                foreach (var entry in Values(path)) if (entry.Data is null) skipped++; else values.Add((entry.Address, entry.Data));
                foreach (var child in SubKeys(path)) waiting.Push($@"{path}\{child}");
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException) { skipped++; }
            if (values.Count > limit) throw new InvalidOperationException($"This key has more than {limit} values. Choose a smaller one.");
        }
        return (RegFile.Header + "\r\n" + RegFile.Write(values) + "\r\n", values.Count, skipped);
    }

    // ---------- Values as text ----------

    public static readonly IReadOnlyList<(RegistryValueKind Kind, string Name)> Types =
    [
        (RegistryValueKind.String, "Text"), (RegistryValueKind.DWord, "Number, 32-bit"), (RegistryValueKind.QWord, "Number, 64-bit"),
        (RegistryValueKind.ExpandString, "Text with variables"), (RegistryValueKind.MultiString, "List of texts"), (RegistryValueKind.Binary, "Binary"),
    ];

    public static string TypeName(RegistryValueKind kind) => Types.FirstOrDefault(t => t.Kind == kind).Name ?? kind.ToString();

    public static string Describe(RegistryData data) => data.Kind switch
    {
        RegistryValueKind.DWord => $"{unchecked((uint)(int)data.Value)} (0x{(int)data.Value:x8})",
        RegistryValueKind.QWord => $"{unchecked((ulong)(long)data.Value)} (0x{(long)data.Value:x16})",
        _ => Edit(data),
    };

    /// <summary>The text shown in the edit box. <see cref="ParseEdit"/> turns it back.</summary>
    public static string Edit(RegistryData data) => data.Kind switch
    {
        RegistryValueKind.DWord => unchecked((uint)(int)data.Value).ToString(CultureInfo.InvariantCulture),
        RegistryValueKind.QWord => unchecked((ulong)(long)data.Value).ToString(CultureInfo.InvariantCulture),
        RegistryValueKind.MultiString => string.Join(Environment.NewLine, (string[])data.Value),
        RegistryValueKind.Binary => Convert.ToHexString((byte[])data.Value),
        _ => (string)data.Value,
    };

    public static RegistryData ParseEdit(RegistryValueKind kind, string text)
    {
        var trimmed = text.Trim();
        var isHex = trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        var (digits, style) = isHex ? (trimmed[2..], NumberStyles.HexNumber) : (trimmed, NumberStyles.None);
        try
        {
            return kind switch
            {
                RegistryValueKind.DWord => RegistryData.DWord(unchecked((int)uint.Parse(digits, style, CultureInfo.InvariantCulture))),
                RegistryValueKind.QWord => new(kind, unchecked((long)ulong.Parse(digits, style, CultureInfo.InvariantCulture))),
                RegistryValueKind.MultiString => new(kind, text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)),
                RegistryValueKind.Binary => new(kind, Convert.FromHexString(string.Concat(text.Where(c => !char.IsWhiteSpace(c) && c != ',')))),
                RegistryValueKind.String or RegistryValueKind.ExpandString => new(kind, text),
                _ => throw new FormatException(),
            };
        }
        catch (Exception e) when (e is FormatException or OverflowException) { throw new FormatException($"\"{trimmed}\" is not valid for the type {TypeName(kind)}."); }
    }
}
