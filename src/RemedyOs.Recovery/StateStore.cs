using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;

namespace RemedyOs.Recovery;

public sealed class StateUnreadableException(SettingScope scope, Exception? inner = null) : InvalidOperationException(
    $"RemedyOs's saved originals ({(scope == SettingScope.Machine ? "HKLM" : "HKCU")}\\{StateStore.Key}) could not be read. "
    + "Nothing will be changed, because a new baseline could overwrite the real one.", inner);

/// <summary>
/// Machine-wide originals go to HKLM, which only administrators can write, so a normal program cannot feed
/// an elevated restore. Per-user originals go to HKCU.
/// </summary>
public sealed class StateStore(IRegistry registry, SettingScope scope)
{
    public const string Key = @"SOFTWARE\RemedyOs";

    internal static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly RegistryAddress _current = new(scope, Key, "State");
    private readonly RegistryAddress _previous = new(scope, Key, "State.previous");

    public SettingScope Scope => scope;

    public StateDocument Load()
    {
        if (registry.Read(_current) is not { } data) return new StateDocument();
        try
        {
            var state = JsonSerializer.Deserialize<StateDocument>((string)data.Value, Json);
            return state is { Schema: StateDocument.CurrentSchema } ? state : throw new StateUnreadableException(scope);
        }
        catch (Exception e) when (e is JsonException or InvalidCastException or NotSupportedException) { throw new StateUnreadableException(scope, e); }
    }

    public void Save(StateDocument state)
    {
        if (registry.Read(_current) is { } old) registry.Write(_previous, old);
        registry.Write(_current, RegistryData.Text(JsonSerializer.Serialize(state, Json)));
    }
}
