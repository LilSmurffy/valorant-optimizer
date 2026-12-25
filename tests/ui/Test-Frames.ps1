<#
.SYNOPSIS
  Checks the frame-time measurement against a test program that shows frames at a known pace. Takes about 15 seconds.
.DESCRIPTION
  Needs an administrator terminal, because only administrators may listen to these events. Shows a small window meanwhile.
.PARAMETER Cli
  remedyos-cli.exe to test. The default is the one in the Release build.
#>
param([string]$Cli = (Join-Path $PSScriptRoot '..\..\src\RemedyOs.UI\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\remedyos-cli.exe'))
$ErrorActionPreference = 'Stop'
$folder = Join-Path $env:TEMP "RemedyOs-frames-$PID"; New-Item -ItemType Directory $folder | Out-Null
try {
    $name = "RemedyOsPresenter$PID"
    Add-Type -OutputAssembly "$folder\$name.exe" -OutputType ConsoleApplication -ReferencedAssemblies System.Windows.Forms, System.Core -TypeDefinition @'
using System; using System.Diagnostics; using System.Runtime.InteropServices; using System.Collections.Generic; using System.Linq; using System.Windows.Forms;
// Shows frames at a known pace: one every 10 ms, and every 50th takes 40 ms. Prints what it really did, second by second
class Presenter {
  [StructLayout(LayoutKind.Sequential)] struct Desc { public uint Width, Height, Num, Den, Format, Scan, Scaling, Count, Quality, Usage, Buffers; public IntPtr Window; public int Windowed; public uint Effect, Flags; }
  [ComImport, Guid("310d36a0-d2e7-4c0a-aa04-6a9d23b8886a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISwapChain { void _1(); void _2(); void _3(); void _4(); void _5(); [PreserveSig] int Present(uint sync, uint flags); }
  [DllImport("d3d11.dll")] static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, uint type, IntPtr software, uint flags, IntPtr levels, uint count, uint sdk, ref Desc desc, [MarshalAs(UnmanagedType.IUnknown)] out object chain, out IntPtr device, out uint level, out IntPtr context);
  [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
  [STAThread] static void Main(string[] args) {
    double seconds = double.Parse(args[0]); timeBeginPeriod(1);
    var form = new Form { Text = "Presenter", Width = 320, Height = 240, ShowInTaskbar = false }; form.Show();
    var d = new Desc { Width = 300, Height = 200, Num = 60, Den = 1, Format = 28, Count = 1, Usage = 0x20, Buffers = 2, Window = form.Handle, Windowed = 1, Effect = 4 };
    object chain; IntPtr device, context; uint level;
    int hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, ref d, out chain, out device, out level, out context);
    if (hr != 0) { Console.WriteLine("no device " + hr.ToString("x")); return; }
    var swap = (ISwapChain)chain; var clock = Stopwatch.StartNew(); var times = new List<double>(); double next = 0; long n = 0;
    while (clock.Elapsed.TotalSeconds < seconds) {
      next += (n % 50 == 49) ? 40 : 10; n++;
      while (clock.Elapsed.TotalMilliseconds < next) if (next - clock.Elapsed.TotalMilliseconds > 2) System.Threading.Thread.Sleep(1);
      swap.Present(0, 0); times.Add(clock.Elapsed.TotalMilliseconds); Application.DoEvents(); }
    var gaps = times.Skip(1).Zip(times, (b, a) => b - a).OrderByDescending(x => x).ToList(); int one = Math.Max(1, gaps.Count / 100);
    Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0} {1:0.0}", gaps.Count * 1000 / gaps.Sum(), 1000 / gaps.Take(one).Average())); } }
'@
    $program = Start-Process "$folder\$name.exe" -ArgumentList 12 -PassThru -NoNewWindow -RedirectStandardOutput "$folder\real.txt"
    Start-Sleep 2
    $report = (& $Cli frames --process $name --seconds 8 --json | Out-String | ConvertFrom-Json)
    [void]$program.WaitForExit(20000)
    $average, $low = (Get-Content "$folder\real.txt").Split(' ') | ForEach-Object { [double]::Parse($_, [Globalization.CultureInfo]::InvariantCulture) }
    'Average: {0:0.0} FPS measured, {1:0.0} real. 1% low: {2:0.0} measured, {3:0.0} real' -f $report.AverageFps, $average, $report.OnePercentLow, $low
    # The two do not cover exactly the same seconds, so allow a small difference
    $ok = [Math]::Abs($report.AverageFps / $average - 1) -lt 0.03 -and [Math]::Abs($report.OnePercentLow / $low - 1) -lt 0.1
    if ($ok) { 'pass' } else { 'FAIL'; exit 1 }
}
finally {
    if ($program -and -not $program.HasExited) { $program.Kill(); $program.WaitForExit() }
    Remove-Item $folder -Recurse -Force
}
