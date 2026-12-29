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
        var folder = CreateProtectedFolder();
        try
        {
            var copy = Path.Combine(folder.FullName, "file" + extension);
            await File.WriteAllBytesAsync(copy, bytes);
            return await use(copy);
        }
        finally { folder.Delete(recursive: true); }
    }

    /// <summary>The same for a file that is too large for the memory. It is checked while it is copied, and what is used later is the copy.</summary>
    public static async Task CopyAsync(string file, string sha256, string copy, CancellationToken cancel = default)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true))
        await using (var to = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
        {
            var buffer = new byte[1 << 20];
            for (int read; (read = await from.ReadAsync(buffer, cancel)) > 0;) { hash.AppendData(buffer, 0, read); await to.WriteAsync(buffer.AsMemory(0, read), cancel); }
        }
        if (Convert.ToHexString(hash.GetHashAndReset()).Equals(sha256, StringComparison.OrdinalIgnoreCase)) return;
        File.Delete(copy);
        throw new InvalidDataException("The file was changed after you approved it. Nothing was done.");
    }

    /// <summary>A new folder that only administrators can open, in Windows\Temp when there is no other wish. Without this, a program without rights could put a library next to an installer that runs with rights.</summary>
    public static DirectoryInfo CreateProtectedFolder(string? path = null)
    {
        var rules = new DirectorySecurity();
        rules.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        rules.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));   // an owner can always change the rules
        foreach (var who in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
            rules.AddAccessRule(new(new SecurityIdentifier(who, null), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var folder = new DirectoryInfo(path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", $"RemedyOs-{Guid.NewGuid():N}"));
        folder.Create(rules);
        return folder;
    }
}
