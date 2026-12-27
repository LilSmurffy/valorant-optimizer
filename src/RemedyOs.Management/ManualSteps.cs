using System.Text.RegularExpressions;
using RemedyOs.Recovery;

namespace RemedyOs.Management;

/// <summary>How to put something back without RemedyOs: a command to type, or where to click. Written into the recovery files.</summary>
public static partial class ManualSteps
{
    public static string For(ItemOriginal item)
    {
        var (target, was) = (item.Target, item.Original);
        // A command is only offered for plain names. The record could have been edited, and people paste what they find here
        if (!Plain().IsMatch(target) || (was is not null && !Plain().IsMatch(was))) return Otherwise();
        return Enum.TryParse<ItemKind>(item.Kind, out var kind) ? kind switch
        {
            ItemKind.Service when was is ServiceHandler.Automatic => Service("auto"),
            ItemKind.Service when was is ServiceHandler.Delayed => Service("delayed-auto"),
            ItemKind.Service when was is ServiceHandler.Manual => Service("demand"),
            ItemKind.Service when was is ServiceHandler.Disabled => Service("disabled"),
            ItemKind.Task when was is Switch.On or Switch.Off => $"schtasks.exe /change /tn '{target}' {(was == Switch.On ? "/enable" : "/disable")}",
            ItemKind.Feature when was is Switch.On or Switch.Off => $"dism.exe /online {(was == Switch.On ? "/enable-feature" : "/disable-feature")} /featurename:'{target}' /norestart",
            ItemKind.Startup when was is Switch.On or Switch.Off => $"In Task Manager, on the page Startup apps, switch '{target[(target.IndexOf('\\') + 1)..]}' {(was == Switch.On ? "on" : "off")}.",
            ItemKind.Dns when target.IndexOf('{') is var at and > 0 => $"Get-NetAdapter | Where-Object InterfaceGuid -eq '{target[at..]}' | Set-DnsClientServerAddress {(was is null or DnsHandler.Automatic ? "-ResetServerAddresses" : $"-ServerAddresses {string.Join(',', was.Split(',').Select(s => $"'{s}'"))}")}",
            ItemKind.PageFile when was is not null => $"In System Properties, Advanced, Performance, Advanced, Virtual memory: {PageFileHandler.Describe(was)}.",
            ItemKind.PowerSetting when was is not null && target.Split('/') is [var plan, var group, var setting, var side] => $"powercfg.exe /set{side}valueindex {plan} {group} {setting} {was}",
            ItemKind.PowerPlan when was is null => $"powercfg.exe /delete {target.Split('/')[0]}",
            ItemKind.ActivePlan when was is not null => $"powercfg.exe /setactive {was}",
            ItemKind.BootOption => was is null ? $"bcdedit.exe /deletevalue '{{current}}' {target}" : $"bcdedit.exe /set '{{current}}' {target} {was}",
            ItemKind.RegistryKey when was is null => $"The key {target} did not exist. It can be deleted if it is empty.",
            _ => Otherwise(),
        } : Otherwise();

        string Service(string start) => $"sc.exe config '{target}' start= {start}";
        string Otherwise() => $"{item.Kind} {target}: put back \"{was ?? "not there"}\" by hand or with RemedyOS.";
    }

    [GeneratedRegex(@"^[\p{L}\p{N} .,:;_+#&(){}\[\]@~!?\\/-]{1,300}\z")] private static partial Regex Plain();
}
