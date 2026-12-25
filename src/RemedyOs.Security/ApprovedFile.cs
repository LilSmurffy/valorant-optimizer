using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace RemedyOs.Security;

/// <summary>
/// A file the user agreed to. The elevated helper gets its path and its SHA-256 on the command line that the user approves,
/// reads it once, and works with those bytes only, so nothing can swap the file in between.
/// </summary>
public static class ApprovedFile
{
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <param name="sha256">What the user approved, or null when this process itself lets the user approve it.</param>
    public static byte[] Read(string file, int maxBytes, string? sha256 = null)
    {
        byte[] bytes;
        using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length > maxBytes) throw new InvalidDataException("The file is too large.");
            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }
        if (sha256 is not null && !IsHash(bytes, sha256)) throw new InvalidDataException("The file was changed after you approved it. Nothing was done.");
        return bytes;
    }

    private static bool IsHash(byte[] bytes, string sha256)
    {
        try { return CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(sha256)); }
        catch (FormatException) { return false; }
    }

    /// <summary>
    /// Gives a Windows tool a copy that only administrators can touch, because the tool reads the file a second time.
    /// Needs administrator rights.
    /// </summary>
    public static async Task<T> WithCopyAsync<T>(byte[] bytes, string extension, Func<string, Task<T>> use)
    {
        var rules = new DirectorySecurity();
        rules.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var who in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
            rules.AddAccessRule(new(new SecurityIdentifier(who, null), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var folder = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", $"RemedyOs-{Guid.NewGuid():N}"));
        folder.Create(rules);
        try
        {
            var copy = Path.Combine(folder.FullName, "file" + extension);
            await File.WriteAllBytesAsync(copy, bytes);
            return await use(copy);
        }
        finally { folder.Delete(recursive: true); }
    }
}
