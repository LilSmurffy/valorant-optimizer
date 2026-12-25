using System.Text;
using System.Text.Json;
using RemedyOs.Core;

namespace RemedyOs.Recovery;

/// <summary>
/// The JSON file that <see cref="RecoveryExport"/> writes, or a backup of Valorant Optimizer. For when the record inside
/// Windows is lost. Anyone could have edited such a file, so whoever takes originals from it checks each one again.
/// </summary>
public sealed record RecoveryFile(StateDocument Machine, StateDocument User, LegacyState? Legacy, DateTimeOffset? Exported)
{
    public const int MaxBytes = 16 * 1024 * 1024;

    public StateDocument Of(SettingScope scope) => scope == SettingScope.Machine ? Machine : User;

    public static RecoveryFile Parse(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("Machine", out var machine) && root.TryGetProperty("User", out var user))
                return new(StateStore.Parse(machine.GetRawText(), SettingScope.Machine), StateStore.Parse(user.GetRawText(), SettingScope.User), null,
                    root.TryGetProperty("Exported", out var time) && time.TryGetDateTimeOffset(out var exported) ? exported : null);
            var legacy = LegacyReader.Parse(text);
            if (legacy.Values.Count > 0 || legacy.ManagedPlan is not null) return new(new(), new(), legacy, null);
        }
        catch (StateUnreadableException e) when (e.Condition == RecordCondition.Newer) { throw new InvalidDataException("This file was made by a newer version of RemedyOs. Use that version to read it.", e); }
        catch (StateUnreadableException e) { throw new InvalidDataException($"This recovery file is damaged. {e.Problem}", e); }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException) { throw new InvalidDataException("This is not a recovery file of RemedyOs or Valorant Optimizer.", e); }
        throw new InvalidDataException("This is not a recovery file of RemedyOs or Valorant Optimizer.");
    }
}
