<#
.SYNOPSIS
  Starts the app and closes it again, many times, in the sandbox. Says how often it did not end by itself, and where it was stuck.
.DESCRIPTION
  A program that hangs while it closes does so once in many times, so one try proves nothing. With the debugger of the Windows SDK, the
  stacks of all threads are written down before the stuck program is ended. Start it through Run-Tests.ps1 -Tests Closing.
.PARAMETER Seconds
  How long to go on.
#>
param([string]$Exe = (Join-Path $PSScriptRoot '..\..\src\RemedyOs.UI\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\RemedyOs.exe'), [int]$Seconds = 60, [int]$Patience = 8)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestKit.ps1')
$Exe = (Resolve-Path $Exe).Path
$until = (Get-Date).AddSeconds($Seconds); $times = @(); $bad = 0; $random = [Random]::new()
while ((Get-Date) -lt $until) {
    Remove-Item $script:Dump -ErrorAction SilentlyContinue
    Start-App $Exe
    # Closing in the middle of different work: right after the start, while a page reads, and after a while
    $page = @('', 'Games', 'Network', 'Services', 'Settings')[$times.Count % 5]
    if ($page) { Open-Page $page }
    Start-Sleep -Milliseconds $random.Next(0, 2500)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $asked = $script:App.CloseMainWindow()
    $ended = $script:App.WaitForExit($Patience * 1000); $took = $clock.Elapsed.TotalSeconds; $times += $took
    if ($ended -and $script:App.ExitCode -eq 0) { continue }
    $bad++
    "start $($times.Count), page '$page': asked $asked, ended $ended after {0:0.0} s, exit code $(if ($ended) { '0x{0:X8}' -f $script:App.ExitCode }), dump $(Test-Path $script:Dump)" -f $took
    if (-not $ended) {
        if ($bad -le 3) { Get-Stacks }
        if (-not $script:App.WaitForExit(20000)) { '  still there 20 seconds later'; Remove-App } else { "  it ended later, exit code 0x{0:X8}" -f $script:App.ExitCode }
    }
}
Remove-Item $script:Data -Recurse -Force -ErrorAction SilentlyContinue
$sorted = @($times | Sort-Object)
"$($times.Count) starts, $bad bad. Closing took {0:0.00} s in the middle, {1:0.00} s at most" -f $sorted[[int][Math]::Floor($sorted.Count / 2)], $sorted[-1]
if ($bad) { 'FAIL'; exit 1 }
'All steps passed.'; exit 0
