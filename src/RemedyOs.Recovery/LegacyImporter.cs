using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Recovery;

public sealed record LegacyValue(RegistryAddress Address, RegistryData? Original);

public sealed record LegacyState(Guid? OriginalPlan, Guid? ManagedPlan, IReadOnlyList<LegacyValue> Values, string Fingerprint);

/// <summary>
/// Reads the originals saved by Valorant Optimizer 1.x and 2.x. Never writes to or deletes them.
/// </summary>
public static class LegacyReader
{
    public static readonly RegistryAddress StateAddress = new(SettingScope.Machine, @"SOFTWARE\ValorantOptimizer", "State");

    // Every registry value those versions could change. A backup file can be edited by anyone, so nothing
    // else is accepted from one: otherwise it could steer an elevated restore.
    private static readonly RegistryAddress[] KnownValues =
    [
        new(SettingScope.Machine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation"),
        new(SettingScope.User, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled"),
        new(SettingScope.User, @"Software\Microsoft\GameBar", "AutoGameModeEnabled"),
    ];
    private const string GpuPreferenceKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    public static LegacyState? ReadInstalled(IRegistry registry) =>
        registry.Read(StateAddress) is { Value: string json } ? Parse(json) : null;

    public static LegacyState Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.TrimStart('\uFEFF'));
            var root = document.RootElement;
            var values = new List<LegacyValue>();
            if (root.TryGetProperty("registry", out var list))
            {
                // PowerShell 5.1 writes a list with one item as either a list or a single object
                var items = list.ValueKind switch
                {
                    JsonValueKind.Array => list.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object).ToArray(),
                    JsonValueKind.Object => [list],
                    _ => [],
                };
                foreach (var item in items)
                    if (ReadValue(item) is { } value) values.Add(value);
            }
            return new LegacyState(ReadGuid(root, "originalPlan"), ReadGuid(root, "ourPlan"), values,
                Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json))));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        {
            throw new FormatException("This is not a Valorant Optimizer backup.", e);
        }
    }

    private static LegacyValue? ReadValue(JsonElement item)
    {
        var address = RegistryAddress.Parse(item.GetProperty("path").GetString()!, item.GetProperty("key").GetString()!);
        if (!IsKnown(address)) return null;
        var isText = item.TryGetProperty("type", out var type) && type.GetString() == nameof(RegistryValueKind.String);
        if (!item.TryGetProperty("original", out var original) || original.ValueKind == JsonValueKind.Null) return new(address, null);
        return new(address, isText ? RegistryData.Text(original.GetString()!) : RegistryData.DWord(unchecked((int)original.GetInt64())));
    }

    private static bool IsKnown(RegistryAddress address) => KnownValues.Contains(address) || IsGpuPreference(address);

    /// <summary>One value for each program, so games that are gone have one too.</summary>
    public static bool IsGpuPreference(RegistryAddress address) => address.Scope == SettingScope.User && address.Key.Equals(GpuPreferenceKey, StringComparison.OrdinalIgnoreCase);

    private static Guid? ReadGuid(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out var id) ? id : null;
}
