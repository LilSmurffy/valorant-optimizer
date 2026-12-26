using System.Globalization;
using Microsoft.Win32;

namespace RemedyOs.Core;

/// <summary>Where a setting lives, and so whether changing it needs administrator rights.</summary>
public enum SettingScope { User, Machine }

/// <summary>One registry value: its hive, key and value name.</summary>
public sealed record RegistryAddress
{
    public SettingScope Scope { get; }
    public string Key { get; }
    public string ValueName { get; }

    public RegistryAddress(SettingScope scope, string key, string valueName)
    {
        Scope = scope;
        Key = key.Trim('\\');
        ValueName = valueName;
    }

    /// <summary>Accepts "HKLM:\..." (PowerShell style) and "HKLM\..." for the two supported hives.</summary>
    public static RegistryAddress Parse(string path, string valueName)
    {
        var parts = path.Split('\\', 2);
        if (parts.Length != 2 || parts[1].Trim('\\').Length == 0) throw new FormatException($"Not a registry path: {path}");
        var scope = parts[0].TrimEnd(':').ToUpperInvariant() switch
        {
            "HKLM" or "HKEY_LOCAL_MACHINE" => SettingScope.Machine,
            "HKCU" or "HKEY_CURRENT_USER" => SettingScope.User,
            _ => throw new FormatException($"Only HKLM and HKCU are supported: {path}"),
        };
        return new RegistryAddress(scope, parts[1], valueName);
    }

    public string Path => (Scope == SettingScope.Machine ? @"HKLM\" : @"HKCU\") + Key;

    public override string ToString() => $@"{Path}\{ValueName}";

    // The registry ignores case, so addresses must too.
    public bool Equals(RegistryAddress? other) => other is not null && Scope == other.Scope
        && string.Equals(Key, other.Key, StringComparison.OrdinalIgnoreCase)
        && string.Equals(ValueName, other.ValueName, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => HashCode.Combine(Scope,
        StringComparer.OrdinalIgnoreCase.GetHashCode(Key), StringComparer.OrdinalIgnoreCase.GetHashCode(ValueName));
}

/// <summary>The type and content of a registry value, with a lossless text form for backups.</summary>
public sealed record RegistryData(RegistryValueKind Kind, object Value)
{
    public static RegistryData DWord(int value) => new(RegistryValueKind.DWord, value);
    public static RegistryData Text(string value) => new(RegistryValueKind.String, value);

    public string Encode() => Kind switch
    {
        RegistryValueKind.DWord => ((int)Value).ToString(CultureInfo.InvariantCulture),
        RegistryValueKind.QWord => ((long)Value).ToString(CultureInfo.InvariantCulture),
        RegistryValueKind.String or RegistryValueKind.ExpandString => (string)Value,
        RegistryValueKind.MultiString => System.Text.Json.JsonSerializer.Serialize((string[])Value),
        RegistryValueKind.Binary => Convert.ToBase64String((byte[])Value),
        _ => throw new NotSupportedException($"Registry type {Kind} cannot be backed up."),
    };

    public static RegistryData Decode(RegistryValueKind kind, string text) => new(kind, kind switch
    {
        RegistryValueKind.DWord => int.Parse(text, CultureInfo.InvariantCulture),
        RegistryValueKind.QWord => long.Parse(text, CultureInfo.InvariantCulture),
        RegistryValueKind.String or RegistryValueKind.ExpandString => text,
        RegistryValueKind.MultiString => System.Text.Json.JsonSerializer.Deserialize<string[]>(text) ?? [],
        RegistryValueKind.Binary => Convert.FromBase64String(text),
        _ => throw new NotSupportedException($"Registry type {kind} cannot be restored."),
    });

    public bool Equals(RegistryData? other) => other is not null && Kind == other.Kind && Encode() == other.Encode();
    public override int GetHashCode() => HashCode.Combine(Kind, Encode());
    public override string ToString() => Encode();
}

public interface IRegistry
{
    /// <summary>Returns null when the value does not exist.</summary>
    RegistryData? Read(RegistryAddress address);
    void Write(RegistryAddress address, RegistryData data);
    void Delete(RegistryAddress address);
    /// <summary>Returns when everything written to this key so far is on the drive.</summary>
    void Flush(RegistryAddress address) { }
}

public sealed class WindowsRegistry : IRegistry
{
    private static RegistryKey Open(SettingScope scope) => RegistryKey.OpenBaseKey(
        scope == SettingScope.Machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);

    public RegistryData? Read(RegistryAddress address)
    {
        using var hive = Open(address.Scope);
        using var key = hive.OpenSubKey(address.Key);
        var value = key?.GetValue(address.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return value is null ? null : new RegistryData(key!.GetValueKind(address.ValueName), value);
    }

    public void Write(RegistryAddress address, RegistryData data)
    {
        using var hive = Open(address.Scope);
        using var key = hive.CreateSubKey(address.Key, writable: true);
        key.SetValue(address.ValueName, data.Value, data.Kind);
    }

    public void Delete(RegistryAddress address)
    {
        using var hive = Open(address.Scope);
        using var key = hive.OpenSubKey(address.Key, writable: true);
        key?.DeleteValue(address.ValueName, throwOnMissingValue: false);
    }

    public void Flush(RegistryAddress address)
    {
        using var hive = Open(address.Scope);
        using var key = hive.OpenSubKey(address.Key, writable: true);
        key?.Flush();
    }
}

/// <summary>
/// Reads real values but keeps every write in memory. Used by sandbox mode and by tests, so the whole
/// apply, verify and restore path can run without touching Windows.
/// </summary>
public sealed class OverlayRegistry(IRegistry? inner = null) : IRegistry
{
    private readonly Dictionary<RegistryAddress, RegistryData?> _written = [];

    /// <summary>Everything written so far. Null means deleted.</summary>
    public IReadOnlyDictionary<RegistryAddress, RegistryData?> Written => _written;

    public RegistryData? Read(RegistryAddress address) =>
        _written.TryGetValue(address, out var data) ? data : inner?.Read(address);

    public void Write(RegistryAddress address, RegistryData data) => _written[address] = data;
    public void Delete(RegistryAddress address) => _written[address] = null;
}
