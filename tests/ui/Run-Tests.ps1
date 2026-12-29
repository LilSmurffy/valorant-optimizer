<#
.SYNOPSIS
  Runs all window tests, a few at the same time, each on an invisible desktop of its own. Nothing appears on the screen, and the PC can be used meanwhile.
.PARAMETER Exe
  RemedyOs.exe to test. The default is the Release build.
.PARAMETER Tests
  Only these parts of Test-App.ps1, Closing, which starts and closes the app again and again, Starting, which also starts it with a file missing, or
  Rehearsal, which goes through the presses of Test-Real.ps1 without changing Windows.
.PARAMETER Share
  Only a part of the parts, for several PCs that share the work: 1/3 is the first of three.
.PARAMETER Screenshots
  Also saves pictures of the pages to this folder.
.PARAMETER Theme
  Dark, Light or System.
#>
param([string]$Exe = (Join-Path $PSScriptRoot '..\..\src\RemedyOs.UI\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\RemedyOs.exe'), [string]$Screenshots, [string]$Theme = 'Dark', [string]$Share, [string[]]$Tests = @('Starting', 'Pages1', 'Pages2', 'Pages3', 'Detector', 'Lab', 'Diagnostics', 'Endurance', 'Endurance2', 'EnduranceKeys', 'Scale', 'Scale2', 'Registry', 'RegistrySearch', 'Palette', 'Power', 'PowerCompare', 'Measured', 'SessionChoice', 'Services', 'Startup', 'Benchmark', 'Optimize', 'Tweaks', 'Profiles', 'Overview', 'Cleanup', 'CleanupFiles', 'CleanupCut', 'Telemetry', 'Drivers', 'Updates', 'Hardware', 'Sound', 'Displays', 'Devices', 'Tools', 'Apps', 'AppCenter', 'AppLists', 'AppCollections', 'AppMissing', 'AppClosing', 'Games', 'Basics', 'Home', 'Network', 'Recovery', 'Repair', 'Library', 'Covers', 'Files', 'Options', 'FirstPage1', 'FirstPage2', 'FirstPage3', 'Reach1', 'Reach2', 'Reach3', 'Rehearsal'), [int]$AtOnce = 4, [int]$Seconds = 240)
$ErrorActionPreference = 'Stop'
# Every part belongs to exactly one share, so all shares together are the whole suite
if ($Share) { $which, $of = [int[]]($Share -split '/'); if ($which -lt 1 -or $which -gt $of) { throw "There is no share $Share." }; $Tests = @(0..($Tests.Count - 1) | Where-Object { $_ % $of -eq $which - 1 } | ForEach-Object { $Tests[$_] }); "Share $Share`: $($Tests -join ', ')" }
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class HiddenDesktop {
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Startup { public int Size; public string Reserved, Desktop, Title; public int X, Y, Width, Height, Columns, Rows, Fill, Flags; public short Show, Extra; public IntPtr More, In, Out, Error; }
  [StructLayout(LayoutKind.Sequential)] struct Started { public IntPtr Process, Thread; public int ProcessId, ThreadId; }
  [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcess(string app, StringBuilder command, IntPtr p, IntPtr t, bool inherit, uint flags, IntPtr env, string folder, ref Startup startup, out Started started);
  // The desktop goes away by itself when the last program on it has ended
  public static int Start(string name, string command) {
    if (CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero) == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
    Startup s = new Startup(); s.Size = Marshal.SizeOf(typeof(Startup)); s.Desktop = "winsta0\\" + name; Started p;
    if (!CreateProcess(null, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, null, ref s, out p)) throw new System.ComponentModel.Win32Exception();
    return p.ProcessId; }
}
'@
$Exe = (Resolve-Path $Exe).Path
$log = Join-Path ([IO.Path]::GetTempPath()) "RemedyOs-ui-log-$PID"; New-Item -ItemType Directory -Force $log | Out-Null
$clock = [Diagnostics.Stopwatch]::StartNew(); $failed = 0; $number = 0
$waiting = [Collections.Generic.Queue[string]]::new($Tests); $running = [Collections.Generic.List[object]]::new()
while ($waiting.Count -or $running.Count) {
    while ($waiting.Count -and $running.Count -lt $AtOnce) {
        $test = $waiting.Dequeue(); $number++; $output = "$log\$number.txt"   # the same part can run several times at once
        $script, $options = if ($test -in 'Closing', 'Starting') { "Test-$test.ps1", '' } elseif ($test -eq 'Rehearsal') { 'Test-Real.ps1', $(if ($Screenshots) { " -Screenshots '$Screenshots'" }) } else { 'Test-App.ps1', " -Part $test -Theme $Theme$(if ($Screenshots) { " -Screenshots '$Screenshots'" })" }
        # The driver needs Windows PowerShell, which brings UI Automation along
        $id = [HiddenDesktop]::Start("RemedyOs-$number-$PID", "powershell.exe -NoProfile -ExecutionPolicy Bypass -Command `"& '$PSScriptRoot\$script' -Exe '$Exe'$options *>&1 | Out-File -Encoding utf8 -Width 400 '$output'; exit `$LASTEXITCODE`"")
        $process = Get-Process -Id $id; [void]$process.Handle
        $running.Add([pscustomobject]@{ Test = $test; Output = $output; Process = $process; Clock = [Diagnostics.Stopwatch]::StartNew() })
    }
    Start-Sleep -Milliseconds 200
    foreach ($run in @($running)) {
        $late = $run.Clock.Elapsed.TotalSeconds -gt $Seconds
        if (-not $run.Process.HasExited -and -not $late) { continue }
        # Only the test and the RemedyOs it started
        if (-not $run.Process.HasExited) { Get-CimInstance Win32_Process -Filter "ParentProcessId=$($run.Process.Id)" | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }; Stop-Process -Id $run.Process.Id -Force; [void]$run.Process.WaitForExit(5000) } else { $late = $false }
        [void]$running.Remove($run)
        "`n$($run.Test), $([int]$run.Clock.Elapsed.TotalSeconds) s"; $text = @(Get-Content $run.Output -ErrorAction SilentlyContinue); $text
        if ($late) { "  FAIL  Not finished after $Seconds seconds." }
        # A script that never began, for example because no part has this name, ends without an error code
        elseif ($text -notcontains 'All steps passed.' -and $run.Process.ExitCode -eq 0) { '  FAIL  It did not run to its end.'; $late = $true }
        if ($late -or $run.Process.ExitCode -ne 0) { $failed++ }
    }
}
"`n$([int]$clock.Elapsed.TotalSeconds) seconds in all."
Remove-Item $log -Recurse -Force
if ($failed) { exit 1 }
