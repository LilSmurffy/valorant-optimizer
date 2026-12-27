using System.Text.RegularExpressions;

namespace RemedyOs.Core;

/// <summary>Takes the names of the account and the PC out of texts that people may pass on to somebody who helps.</summary>
public static class PrivateText
{
    private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string Clean(string text) => Clean(text, Profile, Environment.UserName, Environment.MachineName);

    internal static string Clean(string text, string profile, string user, string machine)
    {
        if (profile.Length > 3) text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        text = Hide(text, user, "(account)", RegexOptions.IgnoreCase);
        // Windows writes the name of the PC in capitals. "LAPTOP" is a name, "Laptop" in the name of a graphics card is not
        return Hide(text, machine, "(this PC)", RegexOptions.None);
    }

    /// <summary>Only whole words. A very short name, such as "PC", is part of too many other things.</summary>
    private static string Hide(string text, string name, string sign, RegexOptions options) =>
        name.Length < 3 ? text : Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}])", sign, options | RegexOptions.CultureInvariant);
}
