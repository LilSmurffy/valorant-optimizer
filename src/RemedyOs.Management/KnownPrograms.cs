using System.Diagnostics;
using Microsoft.Win32;

namespace RemedyOs.Management;

/// <summary>Programs with a documented privacy setting that RemedyOs can change, and the version that is installed. Only reads.</summary>
public static class KnownPrograms
{
    public const string Edge = "edge", VsCode = "vscode", Office = "office";

    public static IReadOnlyDictionary<string, Version> Find()
    {
        var found = new Dictionary<string, Version>();
        void Add(string id, string? version) { if (Parse(version) is { } parsed) found[id] = parsed; }
        using (var edge = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"))
            if (edge?.GetValue(null) is string { Length: > 0 } path && path.Trim('"') is var file && File.Exists(file)) Add(Edge, FileVersionInfo.GetVersionInfo(file).ProductVersion);
        // The name and the maker, both as their own setup writes them. "Insiders" is another program with its own settings
        var code = AppManager.Programs().FirstOrDefault(p => p.Name.StartsWith("Microsoft Visual Studio Code", StringComparison.Ordinal) && !p.Name.Contains("Insiders", StringComparison.Ordinal) && p.Publisher == "Microsoft Corporation");
        Add(VsCode, code?.Version);
        using (var office = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Office\ClickToRun\Configuration")) Add(Office, office?.GetValue("VersionToReport") as string);
        return found;
    }

    internal static Version? Parse(string? text) => Version.TryParse(new string([.. (text ?? "").TakeWhile(c => char.IsAsciiDigit(c) || c == '.')]).TrimEnd('.'), out var version) ? version : null;
}
