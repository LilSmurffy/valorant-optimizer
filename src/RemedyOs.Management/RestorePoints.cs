using System.Management;
using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Management;

public sealed record RestorePoint(int Number, string Description, DateTime Created);

/// <summary>Windows' own restore points, as an extra safety net next to RemedyOs's saved originals.</summary>
public static class RestorePoints
{
    public const string Description = "Made with RemedyOs";
    public const string Recent = "Windows made none, because there is already one from the last 24 hours. That one still protects you.";
    private const string Key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";

    /// <summary>Null when Windows does not say.</summary>
    public static bool? IsProtectionOn()
    {
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = hive.OpenSubKey(Key);
        return key?.GetValue("RPSessionInterval") is int on ? on != 0 : null;
    }

    /// <summary>Needs administrator rights.</summary>
    public static IReadOnlyList<RestorePoint> List()
    {
        using var search = new ManagementObjectSearcher(@"root\default", "SELECT SequenceNumber, Description, CreationTime FROM SystemRestore");
        return [.. search.Get().Cast<ManagementBaseObject>().Select(p => new RestorePoint(Convert.ToInt32(p["SequenceNumber"]), p["Description"] as string ?? "", ManagementDateTimeConverter.ToDateTime((string)p["CreationTime"])))
            .OrderByDescending(p => p.Number)];
    }

    /// <summary>Needs administrator rights. Returns what happened, and never claims a point Windows did not make.</summary>
    public static (bool Made, string Detail) Create()
    {
        const int modifySettings = 12, beginChange = 100, disabled = 1058;
        var before = List().FirstOrDefault()?.Number ?? 0;
        using var restore = new ManagementClass(@"root\default", "SystemRestore", null);
        using var input = restore.GetMethodParameters("CreateRestorePoint");
        (input["Description"], input["RestorePointType"], input["EventType"]) = (Description, modifySettings, beginChange);
        using var result = restore.InvokeMethod("CreateRestorePoint", input, null);
        var code = Convert.ToInt32(result["ReturnValue"]);
        if (code == disabled) return (false, "System protection is off, so Windows cannot make restore points. You can turn it on in System Properties.");
        if (code != 0) return (false, $"Windows refused (code {code}).");
        return List().FirstOrDefault()?.Number > before
            ? (true, "Windows made a restore point.")
            : (false, Recent);
    }
}
