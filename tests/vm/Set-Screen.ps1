<#
.SYNOPSIS
  Gives a throwaway PC of GitHub a screen of an ordinary size. They start with 1024 x 768, where RemedyOS folds its menu.
#>
param([int]$Width = 1920, [int]$Height = 1080)
. (Join-Path $PSScriptRoot 'VmKit.ps1')
Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class Screens {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct Mode {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; public short SpecVersion, DriverVersion, Size, DriverExtra; public int Fields, X, Y, Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public short LogPixels; public int Bits, Width, Height, Flags, Frequency, a, b, c, d, e, f, g, h; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int number, ref Mode mode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsW(ref Mode mode, int flags);
    static Mode New() { var m = new Mode(); m.Size = (short)Marshal.SizeOf(typeof(Mode)); return m; }
    public static string Now() { var m = New(); return EnumDisplaySettingsW(null, -1, ref m) ? m.Width + " x " + m.Height : "unknown"; }
    public static string Set(int width, int height) {
        var best = New(); var found = false; var all = new List<string>();
        for (var i = 0; ; i++) { var m = New(); if (!EnumDisplaySettingsW(null, i, ref m)) break; all.Add(m.Width + "x" + m.Height);
            if (m.Width <= width && m.Height <= height && (!found || m.Width * m.Height > best.Width * best.Height)) { best = m; found = true; } }
        if (!found) return "no fitting mode in: " + string.Join(" ", all);
        return "asked for " + best.Width + " x " + best.Height + ", answer " + ChangeDisplaySettingsW(ref best, 0);
    }
}
'@
"Before: $([Screens]::Now())"; [Screens]::Set($Width, $Height); Start-Sleep 2; "Now: $([Screens]::Now())"
exit 0
