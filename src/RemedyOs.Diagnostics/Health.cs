using RemedyOs.Core;
using RemedyOs.Management;

namespace RemedyOs.Diagnostics;

public enum HealthState { Problem, Attention, Unknown, Fine }

/// <summary>One thing that was looked at. There is no score, because adding up unlike things would say nothing.</summary>
public sealed record HealthCheck(string Id, string Group, HealthState State, string Title, string Detail)
{
    /// <summary>The place in Windows Settings that belongs to it.</summary>
    public string? Settings { get; init; }
    /// <summary>The page of RemedyOs that belongs to it.</summary>
    public string? Page { get; init; }
}

public sealed record DeviceProblem(string Name, int Code);

public sealed record BatteryCapacity(int DesignMilliwattHours, int FullMilliwattHours)
{
    public int Percent => (int)Math.Round(100.0 * FullMilliwattHours / DesignMilliwattHours);
}

/// <summary>What was read. Null always means that Windows did not say.</summary>
public sealed record HealthFacts
{
    public required DateTimeOffset Now { get; init; }
    public required OsInfo Os { get; init; }
    public bool? AntivirusOn { get; init; }
    public bool? FirewallOn { get; init; }
    public bool? AutomaticUpdatesOn { get; init; }
    public DateTimeOffset? UpdatesPausedUntil { get; init; }
    public bool UserAccountControlOn { get; init; } = true;
    public bool? SecureBootOn { get; init; }
    public bool? HasTpm2 { get; init; }
    public bool? MemoryIntegrityOn { get; init; }
    public bool RestartPending { get; init; }
    public TimeSpan Running { get; init; }
    public IReadOnlyList<DeviceProblem>? Devices { get; init; }
    public IReadOnlyList<PhysicalDrive>? Drives { get; init; }
    public IReadOnlyList<VolumeInfo> Volumes { get; init; } = [];
    public bool? TrimOn { get; init; }
    public bool HasBattery { get; init; }
    public BatteryCapacity? Battery { get; init; }
    public IReadOnlyList<WindowsProblem>? Problems { get; init; }
    public bool? RestorePointsOn { get; init; }
    public int SavedOriginals { get; init; }
    public int BackupProblems { get; init; }
    public int ChangedSince { get; init; }
}

/// <summary>Judges what was read. Pure logic, so tests can feed it invented PCs.</summary>
public static class HealthChecks
{
    public const string Security = "Security";
    private const string Windows = "Windows", Hardware = "Hardware", Own = "RemedyOS";
    private const long Gigabyte = 1L << 30;

    /// <summary>When the free updates of each Windows 11 version end, for Home and Pro, and for Enterprise and Education. From Microsoft's lifecycle pages, read on 26 December 2026.</summary>
    private static readonly (int Build, string Name, DateOnly Home, DateOnly Enterprise)[] Versions =
    [
        (22000, "21H2", new(2023, 10, 10), new(2024, 10, 8)), (22621, "22H2", new(2024, 10, 8), new(2025, 10, 14)), (22631, "23H2", new(2025, 11, 11), new(2026, 11, 10)), (26100, "24H2", new(2026, 10, 13), new(2027, 10, 12)),
        (26200, "25H2", new(2027, 10, 12), new(2028, 10, 10)), (26300, "26H2", new(2028, 10, 10), new(2029, 10, 9)), (28000, "26H1", new(2028, 3, 14), new(2029, 3, 13)),
    ];

    public static IReadOnlyList<HealthCheck> Judge(HealthFacts f) =>
    [
        .. new[]
        {
            Protection("antivirus", "Antivirus", f.AntivirusOn, "An antivirus is on.", "No antivirus is on. Turn Windows Security back on: no gain in speed is worth that risk.", "ms-settings:windowsdefender"),
            Protection("firewall", "Firewall", f.FirewallOn, "The firewall is on.", "The firewall is off, at least for one kind of network.", "ms-settings:windowsdefender"),
            Updates(f),
            f.UserAccountControlOn ? Fine("uac", Security, "User Account Control", "Programs have to ask before they get administrator rights.")
                : new("uac", Security, HealthState.Problem, "User Account Control", "It is off, so every program you start gets full administrator rights without asking. Turn it back on in Control Panel > User Accounts > Change User Account Control settings."),
            f.SecureBootOn switch
            {
                true => Fine("secure-boot", Security, "Secure Boot", "On. It keeps harmful software from starting before Windows."),
                false => new("secure-boot", Security, HealthState.Attention, "Secure Boot", "Off, or not supported. Some games with anti-cheat ask for it. It is switched on in the BIOS, and RemedyOS does not change it."),
                _ => Unknown("secure-boot", Security, "Secure Boot"),
            },
            f.HasTpm2 switch
            {
                true => Fine("tpm", Security, "TPM", "Version 2.0 is there and can be used."),
                false => new("tpm", Security, HealthState.Attention, "TPM", "Windows finds no TPM 2.0. Some games with anti-cheat ask for it. Often it only has to be switched on in the BIOS."),
                _ => Unknown("tpm", Security, "TPM"),
            },
            f.MemoryIntegrityOn switch
            {
                true => Fine("memory-integrity", Security, "Memory integrity", "On. It keeps harmful drivers out of the core of Windows."),
                false => new("memory-integrity", Security, HealthState.Attention, "Memory integrity", "Off. It keeps harmful drivers out of the core of Windows, and costs a little speed in some games. Turn it on in Windows Security > Device security, unless you decided against it.") { Settings = "ms-settings:windowsdefender" },
                _ => Unknown("memory-integrity", Security, "Memory integrity"),
            },
            Support(f),
            f.RestartPending ? new("restart", Windows, HealthState.Attention, "Restart", "Windows waits for a restart to finish an update or a change.") : Fine("restart", Windows, "Restart", "Nothing waits for a restart."),
            f.Running.TotalDays >= 14 ? new("running", Windows, HealthState.Attention, "Time since the last restart", $"{(int)f.Running.TotalDays} days. With fast startup, switching the PC off does not count. A restart solves many small problems.")
                : Fine("running", Windows, "Time since the last restart", f.Running.TotalDays >= 1 ? $"{(int)f.Running.TotalDays} day{((int)f.Running.TotalDays == 1 ? "" : "s")}." : $"{(int)f.Running.TotalHours} hours."),
        },
        .. Crashes(f),
        f.Devices switch
        {
            null => Unknown("devices", Hardware, "Devices"),
            [] => Fine("devices", Hardware, "Devices", "Windows reports no device with a problem."),
            { } found => new("devices", Hardware, HealthState.Attention, "Devices", string.Join("\n", found.Select(d => $"{d.Name}: {CodeText(d.Code)} (code {d.Code})"))),
        },
        .. DriveChecks(f),
        .. BatteryCheck(f),
        f.RestorePointsOn switch
        {
            true => Fine("restore-points", Own, "Windows restore points", "On. They are a second safety net next to the originals that RemedyOS saves.") with { Page = "Recovery" },
            false => new("restore-points", Own, HealthState.Attention, "Windows restore points", "Off. Turn them on under Control Panel > System > System protection, for the case that Windows does not start one day.") { Page = "Recovery" },
            _ => Unknown("restore-points", Own, "Windows restore points") with { Page = "Recovery" },
        },
        f.BackupProblems > 0 ? new("originals", Own, HealthState.Problem, "Saved originals", $"{f.BackupProblems} problem{(f.BackupProblems == 1 ? "" : "s")} with what RemedyOS saved.") { Page = "Recovery" }
            : Fine("originals", Own, "Saved originals", f.SavedOriginals == 0 ? "RemedyOS has not changed this PC." : $"{f.SavedOriginals} can go back.") with { Page = "Recovery" },
        f.ChangedSince > 0 ? new("drift", Own, HealthState.Attention, "Changes by others", $"{f.ChangedSince} setting{(f.ChangedSince == 1 ? " is" : "s are")} no longer as RemedyOS left {(f.ChangedSince == 1 ? "it" : "them")}.") { Page = "History" }
            : Fine("drift", Own, "Changes by others", "Everything is as RemedyOS left it.") with { Page = "History" },
    ];

    private static HealthCheck Fine(string id, string group, string title, string detail) => new(id, group, HealthState.Fine, title, detail);
    private static HealthCheck Unknown(string id, string group, string title) => new(id, group, HealthState.Unknown, title, "Windows does not say.");

    private static HealthCheck Protection(string id, string title, bool? on, string good, string bad, string settings) => on switch
    {
        true => Fine(id, Security, title, good), false => new(id, Security, HealthState.Problem, title, bad) { Settings = settings }, _ => Unknown(id, Security, title) with { Settings = settings },
    };

    private static HealthCheck Updates(HealthFacts f)
    {
        const string id = "updates", title = "Windows Update", settings = "ms-settings:windowsupdate";
        // Windows Settings offers five weeks at most
        if (f.UpdatesPausedUntil is { } until && until > f.Now)
            return new(id, Security, (until - f.Now).TotalDays > 40 ? HealthState.Problem : HealthState.Attention, title, $"Updates are paused until {until.ToLocalTime():d}.{((until - f.Now).TotalDays > 40 ? " That is longer than Windows itself offers, so another program set it. Known holes stay open." : "")}") { Settings = settings };
        return f.AutomaticUpdatesOn switch
        {
            true => Fine(id, Security, title, "Updates install by themselves."),
            false => new(id, Security, HealthState.Problem, title, "Automatic updates are off. Without them, known holes stay open.") { Settings = settings },
            _ => Unknown(id, Security, title) with { Settings = settings },
        };
    }

    private static HealthCheck Support(HealthFacts f)
    {
        const string id = "version", title = "Windows version", settings = "ms-settings:windowsupdate";
        var today = DateOnly.FromDateTime(f.Now.LocalDateTime);
        // Long-term editions have dates of their own
        if (f.Os.Edition.Contains("EnterpriseS", StringComparison.OrdinalIgnoreCase)) return Fine(id, Windows, title, $"{f.Os.Name}, a long-term edition with its own dates.");
        if (f.Os.Build < 22000) return new(id, Windows, HealthState.Attention, title, "The free updates of Windows 10 ended on 14 October 2025. Without Extended Security Updates, known holes stay open. Windows 11 is the safe choice if this PC can run it.") { Settings = settings };
        if (Versions.LastOrDefault(v => v.Build == f.Os.Build) is not { Build: > 0 } version) return new(id, Windows, HealthState.Unknown, title, $"Build {f.Os.Build} is not in the list of this RemedyOS.");
        var end = f.Os.IsEnterprise ? version.Enterprise : version.Home;
        return end < today ? new(id, Windows, HealthState.Attention, title, $"The updates of version {version.Name} ended on {end:d}. Install a newer version in Windows Update.") { Settings = settings }
            : Fine(id, Windows, title, $"Version {version.Name} gets updates until {end:d}.{(f.Os.IsInsider ? " This is a preview from the Windows Insider Program, where things can break." : "")}");
    }

    private static IEnumerable<HealthCheck> Crashes(HealthFacts f)
    {
        const string page = "Diagnostics";
        if (f.Problems is not { } all) { yield return Unknown("crashes", Windows, "Crashes") with { Page = page }; yield break; }
        int Count(ProblemKind kind) => all.Count(p => p.Kind == kind);
        static string Times(int n) => n == 1 ? "once" : $"{n} times";
        var (blue, sudden) = (Count(ProblemKind.BlueScreen), Count(ProblemKind.SuddenStop));
        yield return blue > 0 ? new("crashes", Windows, HealthState.Problem, "Crashes of Windows", $"Windows stopped with an error {Times(blue)} in the last {EventLogs.Days} days.") { Page = page }
            : sudden > 1 ? new("crashes", Windows, HealthState.Attention, "Crashes of Windows", $"The PC stopped {Times(sudden)} without shutting down in the last {EventLogs.Days} days. If you did not do that yourself, look at the power supply and the heat.") { Page = page }
            : Fine("crashes", Windows, "Crashes of Windows", $"None in the last {EventLogs.Days} days.") with { Page = page };
        var worst = all.Where(p => p.Kind is ProblemKind.ProgramCrash or ProblemKind.ProgramHang && p.Subject.Length > 0).GroupBy(p => p.Subject, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).FirstOrDefault();
        yield return worst is not null && worst.Count() >= 5 ? new("programs", Windows, HealthState.Attention, "Crashes of programs", $"{worst.Key} stopped {Times(worst.Count())} in the last {EventLogs.Days} days.") { Page = page }
            : Fine("programs", Windows, "Crashes of programs", worst is null ? $"None in the last {EventLogs.Days} days." : $"{Count(ProblemKind.ProgramCrash) + Count(ProblemKind.ProgramHang)} in the last {EventLogs.Days} days. No program stands out.") with { Page = page };
        if (Count(ProblemKind.GraphicsReset) is > 0 and var resets)
            yield return new("graphics-resets", Hardware, HealthState.Attention, "Graphics driver", $"It stopped answering {Times(resets)} in the last {EventLogs.Days} days. Try another driver version, and undo any overclocking.") { Page = page };
        if (Count(ProblemKind.HardwareError) is > 0 and var errors)
            yield return new("hardware-errors", Hardware, HealthState.Problem, "Errors of the hardware", $"The processor, the memory or a card reported an error {Times(errors)} in the last {EventLogs.Days} days. Undo any overclocking or undervolting first.") { Page = page };
        if (all.Where(p => p.Kind == ProblemKind.FileSystemError).ToList() is { Count: > 0 } broken)
        {
            var names = string.Join(", ", broken.Select(b => b.Subject).Where(s => s.Length > 0).Distinct());
            yield return new("file-system", Hardware, HealthState.Problem, "File system", $"Windows found damage {Times(broken.Count)} in the last {EventLogs.Days} days{(names.Length > 0 ? $" on {names}" : "")}. Save your important files. Then right-click the drive in Explorer and choose Properties > Tools > Check.") { Page = page };
        }
        if (Count(ProblemKind.DriveError) is > 0 and var late)
            yield return new("drive-errors", Hardware, HealthState.Attention, "Answers of the drives", $"A drive answered late or with an error {Times(late)} in the last {EventLogs.Days} days. Save your important files, and check the cable of a drive that has one.") { Page = page };
    }

    private static IEnumerable<HealthCheck> DriveChecks(HealthFacts f)
    {
        const string page = "Storage";
        if (f.Drives is null) yield return Unknown("drives", Hardware, "Health of the drives") with { Page = page };
        else
        {
            var bad = f.Drives.Where(d => d.Health is "Warning" or "Unhealthy" || d.WearPercent >= 90).ToList();
            yield return bad.Count > 0 ? new("drives", Hardware, HealthState.Problem, "Health of the drives", $"{string.Join(", ", bad.Select(d => d.Name))}: Windows reports a problem, or the drive is nearly worn out. Save your files now.") { Page = page }
                : Fine("drives", Hardware, "Health of the drives", string.Join(", ", f.Drives.Select(d => $"{d.Name}: {(d.Health == "Unknown" ? "does not say" : "healthy")}{(d.WearPercent is { } w ? $", {w} % worn" : "")}")) + ".") with { Page = page };
        }
        foreach (var v in f.Volumes.Where(v => v.IsSystem))
        {
            var text = $"{v.FreeBytes / (double)Gigabyte:0} GB of {v.TotalBytes / (double)Gigabyte:0} GB are free on {v.Letter}.";
            yield return v.FreeBytes < 5 * Gigabyte ? new("space", Hardware, HealthState.Problem, "Free space", $"{text} Windows needs more to install updates.") { Page = page }
                : v.FreeBytes < 20 * Gigabyte || v.FreeBytes < v.TotalBytes / 20 ? new("space", Hardware, HealthState.Attention, "Free space", $"{text} Nearly full SSDs get slower, and big updates need about 20 GB.") { Page = page }
                : Fine("space", Hardware, "Free space", text) with { Page = page };
        }
        if (f.TrimOn == false) yield return new("trim", Hardware, HealthState.Attention, "TRIM", "It is off. SSDs need it to stay fast.") { Page = page };
    }

    private static IEnumerable<HealthCheck> BatteryCheck(HealthFacts f)
    {
        if (!f.HasBattery) yield break;
        yield return f.Battery is not { } b ? Unknown("battery", Hardware, "Battery")
            : b.Percent < 60 ? new("battery", Hardware, HealthState.Attention, "Battery", $"It holds {b.Percent} % of what it held when it was new ({b.FullMilliwattHours / 1000.0:0} of {b.DesignMilliwattHours / 1000.0:0} Wh). A new one would bring back the time without a charger.") { Settings = "ms-settings:powersleep" }
            : Fine("battery", Hardware, "Battery", $"It holds {Math.Min(100, b.Percent)} % of what it held when it was new ({b.FullMilliwattHours / 1000.0:0} of {b.DesignMilliwattHours / 1000.0:0} Wh).");
    }

    /// <summary>The codes of Device Manager that people meet most.</summary>
    /// <summary>Windows' codes for devices with a problem, in words.</summary>
    public static string CodeText(int code) => code switch
    {
        1 => "not set up correctly", 10 => "cannot start", 12 => "not enough free resources", 14 => "needs a restart", 18 => "the driver has to be installed again", 28 => "has no driver", 31 => "does not work properly", 32 => "its service is switched off",
        37 or 39 or 40 or 41 => "the driver does not load", 43 => "stopped because it reported problems", 48 => "the driver was blocked, because it is known to cause problems", 52 => "the driver has no valid signature", 56 => "Windows is still setting it up", _ => "has a problem",
    };
}
