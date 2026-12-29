<#
.SYNOPSIS
  Looks at RemedyOS with other display scales, larger text, high contrast and without animations, and uses it with real keys and the mouse.
.DESCRIPTION
  Changes the display settings of Windows, and needs the window in front, so only on the throwaway PCs of GitHub. RemedyOS runs in the sandbox.
.PARAMETER Exe
  RemedyOs.exe to test.
#>
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Screenshots)
. (Join-Path $PSScriptRoot 'VmKit.ps1')
$test = Join-Path $script:Project 'tests\ui\Test-App.ps1'; [void](New-Item -ItemType Directory -Force $Screenshots)
& (Join-Path $PSScriptRoot 'Set-Screen.ps1') -Width 1920 -Height 1080
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Looks {
    static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] path, ref uint modes, byte[] mode, IntPtr id);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(byte[] packet);
    static byte[] Packet(int type, int size, byte[] path) { var p = new byte[size]; BitConverter.GetBytes(type).CopyTo(p, 0); BitConverter.GetBytes(size).CopyTo(p, 4); Array.Copy(path, 0, p, 8, 12); return p; }
    // The same question and answer as the page "Display" of Windows Settings: numbers -3 and -4, which Microsoft does not document
    public static string Scale(int percent) {
        uint paths, modes; GetDisplayConfigBufferSizes(2, out paths, out modes); var path = new byte[72 * paths]; var mode = new byte[64 * modes];
        var error = QueryDisplayConfig(2, ref paths, path, ref modes, mode, IntPtr.Zero); if (error != 0 || paths == 0) return "no screen, error " + error;
        var ask = Packet(-3, 32, path); error = DisplayConfigGetDeviceInfo(ask); if (error != 0) return "Windows does not say the scale, error " + error;
        int least = BitConverter.ToInt32(ask, 20), now = BitConverter.ToInt32(ask, 24), most = BitConverter.ToInt32(ask, 28), wanted = Array.IndexOf(Steps, percent) + least;
        if (wanted > most) return "not possible on this screen, at most " + Steps[most - least] + " %";
        var set = Packet(-4, 24, path); BitConverter.GetBytes(wanted).CopyTo(set, 20); error = DisplayConfigSetDeviceInfo(set);
        return error == 0 ? "ok" : "refused, error " + error; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct HighContrast { public int Size, Flags; public IntPtr Scheme; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SystemParametersInfoW(uint action, uint size, ref HighContrast value, uint how);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfoW(uint action, uint size, IntPtr value, uint how);
    public static bool Contrast(bool on) { var h = new HighContrast(); h.Size = Marshal.SizeOf(typeof(HighContrast)); h.Flags = on ? 1 : 0; h.Scheme = Marshal.StringToHGlobalUni("High Contrast Black"); return SystemParametersInfoW(0x43, (uint)h.Size, ref h, 3); }
    public static bool Animations(bool on) { return SystemParametersInfoW(0x1043, 0, on ? (IntPtr)1 : IntPtr.Zero, 3); }
}
'@
function Invoke-Look([string]$Name, [string]$Part = 'Look', [string]$Theme = 'Dark') {
    "`n$Name"; $env:REMEDYOS_LOOK = $Name -replace '[^\w]+', '-'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File $test -Part $Part -Exe $Exe -Screenshots $Screenshots -Theme $Theme; if ($LASTEXITCODE) { $script:Failed++ }
}
# Windows shows a window of its own to a new account, about privacy, which comes in front of everything and takes the keys
foreach ($p in Get-Process WWAHost, UserOOBEBroker -ErrorAction SilentlyContinue) { "In the way, and ended: $($p.ProcessName)"; Stop-Process $p -Force -ErrorAction SilentlyContinue }
foreach ($scale in 100, 125, 150, 175, 200) { $answer = [Looks]::Scale($scale); "`nScale ${scale} %: $answer"; if ($answer -eq 'ok') { Start-Sleep 3; Invoke-Look "Scale $scale" } }
[void][Looks]::Scale(100); Start-Sleep 2
# A Full HD screen with 200 % has as much room as a window of 960 x 540 with 100 %. The screens of GitHub do not go beyond 175 %
$env:REMEDYOS_SIZE = '960x540'; Invoke-Look 'Room of 200'; $env:REMEDYOS_SIZE = ''
Invoke-Look 'Light' 'Look' 'Light'
# The same values as Windows Settings, Accessibility, Text size
$text = 'HKCU:\Software\Microsoft\Accessibility'; if (-not (Test-Path $text)) { [void](New-Item $text -Force) }
Set-ItemProperty $text TextScaleFactor 150 -Type DWord; Invoke-Look 'Text 150'; Set-ItemProperty $text TextScaleFactor 100 -Type DWord
"`nWithout animations: $([Looks]::Animations($false))"; Invoke-Look 'Without animations'; [void][Looks]::Animations($true)
"`nHigh contrast: $([Looks]::Contrast($true))"; Start-Sleep 3; Invoke-Look 'High contrast'; [void][Looks]::Contrast($false); Start-Sleep 3
Invoke-Look 'Keys' 'Keys'
Invoke-Look 'Mouse' 'Mouse'
Complete-Test
