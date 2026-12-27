using Microsoft.Win32;

namespace RemedyOs.Packages;

/// <summary>
/// Windows Package Manager keeps its own copy of what is installed. On an account that never had an app of its own, that copy does not
/// notice when such an app is removed, until Windows Package Manager is started again. So whether an entry is still there is read from Windows.
/// </summary>
internal static class LocalEntry
{
    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\";

    /// <param name="localId">Such as ARP\User\X64\jqlang.jq. Apps from the Store have other names, and their list is always right.</param>
    /// <param name="exists">Whether a place in the registry has a key with this name.</param>
    public static bool IsGone(string? localId, Func<RegistryHive, RegistryView, string, bool>? exists = null)
    {
        if (localId?.Split('\\', 4) is not ["ARP", "User" or "Machine", _, { Length: > 0 } name] parts) return false;
        exists ??= Exists;
        return parts[1] == "User" ? !exists(RegistryHive.CurrentUser, RegistryView.Default, name)
            : !exists(RegistryHive.LocalMachine, RegistryView.Registry64, name) && !exists(RegistryHive.LocalMachine, RegistryView.Registry32, name);
    }

    private static bool Exists(RegistryHive hive, RegistryView view, string name)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var key = root.OpenSubKey(Uninstall + name);
            return key is not null;
        }
        // Not allowed to look means that nobody knows, and then Windows Package Manager is right
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException) { return true; }
    }
}
