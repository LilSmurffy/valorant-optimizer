using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace RemedyOs.Security;

/// <summary>Who signed a program, as Windows itself checks it (Authenticode).</summary>
/// <param name="Publisher">The company in the certificate. Only there when the signature is right.</param>
/// <param name="Problem">Why Windows does not accept it. Null when it does.</param>
public sealed record FileSignature(string? Publisher, string? Problem)
{
    public bool IsValid => Problem is null;

    /// <param name="online">Also asks the issuer whether the certificate was withdrawn. If the issuer cannot be reached, the signature does not count.</param>
    public static FileSignature Read(string file, bool online)
    {
        const uint NoWindow = 2, WholeChain = 1, IsFile = 1, Verify = 1, Close = 2, ExcludeRoot = 0x80, OnlyKnown = 0x1000;
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");   // WINTRUST_ACTION_GENERIC_VERIFY_V2
        var path = Marshal.StringToHGlobalUni(file);
        var info = new FileInfoData { Size = (uint)Marshal.SizeOf<FileInfoData>(), Path = path };
        var infoPointer = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfoData>());
        Marshal.StructureToPtr(info, infoPointer, false);
        var data = new TrustData { Size = (uint)Marshal.SizeOf<TrustData>(), Ui = NoWindow, Revocation = online ? WholeChain : 0, Choice = IsFile, File = infoPointer, State = Verify, Flags = online ? ExcludeRoot : OnlyKnown };
        try
        {
            var code = WinVerifyTrust(-1, ref action, ref data);
            if (code != 0) return new(null, Explain(code));
            var signer = WTHelperGetProvSignerFromChain(WTHelperProvDataFromStateData(data.StateData), 0, false, 0);
            var entry = signer == 0 ? 0 : WTHelperGetProvCertFromChain(signer, 0);
            if (entry == 0) return new(null, "Windows did not say who signed it.");
            using var certificate = new X509Certificate2(Marshal.ReadIntPtr(entry, nint.Size));   // CRYPT_PROVIDER_CERT: its size, then the certificate
            const string Organization = "2.5.4.10";
            var company = certificate.SubjectName.EnumerateRelativeDistinguishedNames().FirstOrDefault(n => !n.HasMultipleElements && n.GetSingleElementType().Value == Organization)?.GetSingleElementValue();
            return (company ?? certificate.GetNameInfo(X509NameType.SimpleName, false)) is { Length: > 0 } name ? new(name, null) : new(null, "The certificate has no name.");
        }
        finally
        {
            data.State = Close;
            _ = WinVerifyTrust(-1, ref action, ref data);
            Marshal.FreeHGlobal(infoPointer);
            Marshal.FreeHGlobal(path);
        }
    }

    private static string Explain(int code) => unchecked((uint)code) switch
    {
        0x800B0100 or 0x800B0003 => "It has no signature.",
        0x80096010 => "It was changed after it was signed.",
        0x800B0101 => "The certificate is out of date.",
        0x800B0109 or 0x800B010A => "Windows does not know who issued the certificate.",
        0x800B010C or 0x80092010 => "The certificate was withdrawn.",
        0x80092012 or 0x80092013 or 0x800B010E => "It could not be found out whether the certificate was withdrawn. Check the connection.",
        0x800B0111 or 0x800B0004 => "This PC does not trust the signature.",
        _ => "Windows does not accept the signature.",
    } + $" (0x{code:X8})";

    [StructLayout(LayoutKind.Sequential)] private struct FileInfoData { public uint Size; public nint Path, Handle, Known; }
    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size; public nint Policy, Sip; public uint Ui, Revocation, Choice; public nint File; public uint State; public nint StateData, Address; public uint Flags, Context; public nint Settings;
    }

    [DllImport("wintrust.dll")] private static extern int WinVerifyTrust(nint window, ref Guid action, ref TrustData data);
    [DllImport("wintrust.dll")] private static extern nint WTHelperProvDataFromStateData(nint state);
    [DllImport("wintrust.dll")] private static extern nint WTHelperGetProvSignerFromChain(nint provider, uint signer, [MarshalAs(UnmanagedType.Bool)] bool counter, uint counterSigner);
    [DllImport("wintrust.dll")] private static extern nint WTHelperGetProvCertFromChain(nint signer, uint certificate);
}
