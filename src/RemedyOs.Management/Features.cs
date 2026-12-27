using System.Diagnostics;
using System.Management;
using System.Text.RegularExpressions;
using RemedyOs.Core;

namespace RemedyOs.Management;

public sealed record FeatureEntry(string Name, string Title, bool IsEnabled, string? Protected, string? Guidance);

/// <summary>Optional Windows features, switched by Windows' own servicing tool. Files are kept, so a feature can always come back.</summary>
public sealed partial class FeatureHandler : IItemHandler
{
    private static readonly string[] ProtectedNames = ["Windows-Defender", "NetFx4", "WindowsServerBackup", "SearchEngine-Client-Package"];

    private static readonly Dictionary<string, string> Notes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SMB1Protocol"] = "Old and unsafe way to share files. Microsoft advises to keep it off, unless you need a very old network device.",
        ["MicrosoftWindowsPowerShellV2Root"] = "Old and less safe PowerShell. Microsoft is removing it from Windows.",
        ["TelnetClient"] = "Sends everything unencrypted. Only for testing old equipment.",
        ["VirtualMachinePlatform"] = "Needed for WSL 2, Android emulators and some virtual machines.",
        ["Microsoft-Hyper-V-All"] = "Runs virtual machines. Other virtual machine programs may use it as well.",
        ["Microsoft-Windows-Subsystem-Linux"] = "Runs Linux programs.",
        ["Containers-DisposableClientVM"] = "Windows Sandbox: a throw-away Windows for trying programs.",
        ["DirectPlay"] = "Only for some very old games.",
        ["LegacyComponents"] = "Holds DirectPlay, for some very old games.",
        ["Printing-PrintToPDFServices-Features"] = "Lets every program save as PDF.",
        ["NetFx3"] = ".NET Framework 3.5, needed by many older programs.",
    };

    public static string? FindProtected(string name) => ProtectedNames.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) ? "Windows itself" : null;

    public SettingScope ScopeOf(string target) => SettingScope.Machine;

    public string? Read(string target)
    {
        if (!FeatureName().IsMatch(target)) return null;
        using var search = new ManagementObjectSearcher($"SELECT InstallState FROM Win32_OptionalFeature WHERE Name='{target}'");
        foreach (var feature in search.Get()) using (feature) return Convert.ToInt32(feature["InstallState"]) == 1 ? Switch.On : Switch.Off;
        return null;
    }

    public string? Refuse(string target, string? value) =>
        value is not (Switch.On or Switch.Off) ? $"'{value}' is not a state."
        : !FeatureName().IsMatch(target) ? "This is not a feature name."
        : FindProtected(target) is { } area ? $"RemedyOS does not change this feature: it belongs to {area}."
        : Read(target) is null ? "Windows has no feature with this name." : null;

    public WriteResult Write(string target, string? value)
    {
        const int restartNeeded = 3010;
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "dism.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (var argument in new[] { "/Online", "/English", "/NoRestart", value == Switch.On ? "/Enable-Feature" : "/Disable-Feature", $"/FeatureName:{target}" }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode is not (0 or restartNeeded))
            throw new InvalidOperationException($"Windows refused (code {process.ExitCode}). {output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0 && !l.StartsWith("The DISM log", StringComparison.Ordinal))}");
        return process.ExitCode == restartNeeded ? WriteResult.AfterRestart : WriteResult.Done;
    }

    public static IReadOnlyList<FeatureEntry> List()
    {
        var list = new List<FeatureEntry>();
        using var search = new ManagementObjectSearcher("SELECT Name, Caption, InstallState FROM Win32_OptionalFeature");
        foreach (var f in search.Get())
            using (f)
                if ((string)f["Name"] is var name && Convert.ToInt32(f["InstallState"]) is 1 or 2)
                    list.Add(new(name, f["Caption"] as string is { Length: > 0 } caption ? caption : name, Convert.ToInt32(f["InstallState"]) == 1, FindProtected(name), Notes.GetValueOrDefault(name)));
        return [.. list.OrderBy(f => f.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    [GeneratedRegex(@"^[A-Za-z0-9_.\-]{1,200}\z")] private static partial Regex FeatureName();
}
