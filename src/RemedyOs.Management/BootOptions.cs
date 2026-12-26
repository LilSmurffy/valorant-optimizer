using System.Management;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Security;

namespace RemedyOs.Management;

/// <summary>Where the boot options of the running Windows are kept.</summary>
public interface IBootOptions
{
    string? Read(string option);
    void Write(string option, string? value);
    /// <summary>False when only the options Windows was started with can be seen.</summary>
    bool IsExact { get; }
}

/// <summary>
/// The four timer options of the Windows boot loader that Microsoft documents as "should only be used for debugging". They are
/// the only boot options RemedyOs knows: it can take them away, and put back what was there. Everything else in the boot
/// settings, such as signature checks and Secure Boot, stays out of reach.
/// </summary>
public sealed class BootOptionHandler(IBootOptions store) : IItemHandler
{
    public const string On = "Yes", Off = "No";
    public static readonly IReadOnlyList<string> Options = ["useplatformclock", "useplatformtick", "disabledynamictick", "tscsyncpolicy"];
    public static readonly IReadOnlyList<string> SyncPolicies = ["Default", "Legacy", "Enhanced"];

    public SettingScope ScopeOf(string target) => SettingScope.Machine;
    public bool IsExact => store.IsExact;
    public string? Read(string target) => Options.Contains(target) ? store.Read(target) : null;

    public string? Refuse(string target, string? value) =>
        !Options.Contains(target) ? "RemedyOs does not change this boot option."
        : value is null || (target == "tscsyncpolicy" ? SyncPolicies.Contains(value) : value is On or Off) ? null : $"'{value}' is not possible for {target}.";

    public WriteResult Write(string target, string? value)
    {
        store.Write(target, value);
        if (store.Read(target) is var now && now != value) throw new InvalidOperationException($"Windows did not keep the change: it is {ItemEngine.Show(now)}, not {ItemEngine.Show(value)}.");
        return WriteResult.AfterRestart;
    }
}

/// <summary>Through Windows' own interface for boot settings. Its numbers are in Microsoft's list of BcdOSLoaderElementTypes and in bcdedit.exe.</summary>
public sealed class WindowsBootOptions : IBootOptions
{
    private static readonly Dictionary<string, uint> Numbers = new() { ["useplatformclock"] = 0x260000A2, ["useplatformtick"] = 0x260000A4, ["disabledynamictick"] = 0x260000A5, ["tscsyncpolicy"] = 0x250000A6 };
    /// <summary>Always means "the Windows that is running".</summary>
    private const string Current = "root\\WMI:BcdObject.Id=\"{fa926493-6f1c-4193-a414-58f0b2456d1e}\",StoreFilePath=\"\"";

    public bool IsExact => Elevation.IsAdministrator;

    public string? Read(string option) => IsExact ? ReadStore(option) : ReadStarted(option, Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control", "SystemStartOptions", "") as string ?? "");

    /// <summary>Everyone may read the options that Windows was started with. The boot settings themselves are for administrators only.</summary>
    public static string? ReadStarted(string option, string startOptions)
    {
        foreach (var part in startOptions.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var (name, value) = part.Split('=', 2) is [var n, var v] ? (n, v) : (part, "");
            if (!name.TrimStart('/').Equals(option, StringComparison.OrdinalIgnoreCase)) continue;
            if (option != "tscsyncpolicy") return value.Equals("no", StringComparison.OrdinalIgnoreCase) ? BootOptionHandler.Off : BootOptionHandler.On;
            return BootOptionHandler.SyncPolicies.FirstOrDefault(p => p.Equals(value, StringComparison.OrdinalIgnoreCase)) ?? BootOptionHandler.SyncPolicies[0];
        }
        return null;
    }

    private static ManagementObject Open() => new(new ManagementScope(@"root\WMI", new ConnectionOptions { Impersonation = ImpersonationLevel.Impersonate, EnablePrivileges = true }), new ManagementPath(Current), null);

    private static string? ReadStore(string option)
    {
        const int NotFound = unchecked((int)0xD0000225);   // "not found" of the kernel, as an HRESULT
        using var boot = Open();
        using var input = boot.GetMethodParameters("GetElement");
        input["Type"] = Numbers[option];
        try
        {
            using var output = boot.InvokeMethod("GetElement", input, null);
            if (output["ReturnValue"] is not true || output["Element"] is not ManagementBaseObject element) return null;
            using (element)
                return option == "tscsyncpolicy" ? BootOptionHandler.SyncPolicies.ElementAtOrDefault((int)Convert.ToInt64(element["Integer"])) ?? BootOptionHandler.SyncPolicies[0]
                    : element["Boolean"] is true ? BootOptionHandler.On : BootOptionHandler.Off;
        }
        // The option is not set. Which of the two Windows throws depends on its version.
        catch (ManagementException) { return null; }
        catch (System.Runtime.InteropServices.COMException e) when (e.HResult == NotFound) { return null; }
    }

    public void Write(string option, string? value)
    {
        using var boot = Open();
        var method = value is null ? "DeleteElement" : option == "tscsyncpolicy" ? "SetIntegerElement" : "SetBooleanElement";
        using var input = boot.GetMethodParameters(method);
        input["Type"] = Numbers[option];
        if (method == "SetIntegerElement") input["Integer"] = (ulong)BootOptionHandler.SyncPolicies.ToList().IndexOf(value!);
        if (method == "SetBooleanElement") input["Boolean"] = value == BootOptionHandler.On;
        using var output = boot.InvokeMethod(method, input, null);
        if (output["ReturnValue"] is not true) throw new InvalidOperationException("Windows did not accept the change of the boot option.");
    }
}
