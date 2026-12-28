<#
.SYNOPSIS
  Measures startup time, idle memory and idle CPU of RemedyOs on this PC. Takes about a minute.
.DESCRIPTION
  Sandbox mode only. Close other heavy programs first and do not touch the window. CPU is a share of the whole
  processor, as Task Manager shows it. Memory is given twice: the private working set, which Task Manager shows,
  and the full working set, which also counts Windows files shared with other programs.
.PARAMETER Exe
  RemedyOs.exe to measure. Use the published build: a normal build starts slower.
#>
#Requires -PSEdition Desktop
param([Parameter(Mandatory)][string]$Exe, [int]$Starts = 5, [int]$Seconds = 15)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'AppDriver.ps1')
$Exe = (Resolve-Path $Exe).Path

$times = foreach ($i in 1..$Starts) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Start-App $Exe; $window = $clock.ElapsedMilliseconds
    # Up to 4.0, Home had live readings. Now it says how many things need a look, once the PC was read
    [void](Wait-For { (Get-Texts) -match '^\d+ %$|^\d+ things? to look at in PC health' } 'what RemedyOS found out about the PC'); $live = $clock.ElapsedMilliseconds
    Stop-App
    [pscustomobject]@{ Window = $window; Live = $live }
}
function Get-Median($Values) { @($Values | Sort-Object)[[int][Math]::Floor(@($Values).Count / 2)] }

# A fresh start that UI Automation never looks into, because that alone costs the app memory and CPU
$app = Start-Process $Exe -ArgumentList '--sandbox' -PassThru; [void]$app.Handle
function Measure-Idle([string]$State) {
    $app.Refresh(); $cpu = $app.TotalProcessorTime; $clock = [Diagnostics.Stopwatch]::StartNew()
    Start-Sleep $Seconds
    $app.Refresh(); $used = ($app.TotalProcessorTime - $cpu).TotalSeconds / $clock.Elapsed.TotalSeconds / [Environment]::ProcessorCount
    $private = (Get-CimInstance Win32_PerfRawData_PerfProc_Process -Filter "IDProcess=$($app.Id)").WorkingSetPrivate
    [pscustomobject]@{ State = $State; 'CPU %' = [Math]::Round(100 * $used, 2); 'Private working set MB' = [Math]::Round($private / 1MB); 'Working set MB' = [Math]::Round($app.WorkingSet64 / 1MB) }
}
try {
    Start-Sleep 8
    $idle = @(Measure-Idle 'Home open')
    $app.Refresh(); [void][WindowShot]::Minimize($app.MainWindowHandle); Start-Sleep 2
    $idle += Measure-Idle 'Minimized'
}
finally { [void]$app.CloseMainWindow(); if (-not $app.WaitForExit(8000)) { Stop-Process -Id $app.Id } }

"Started $Starts times. Milliseconds until the window is there: first $($times[0].Window), median $(Get-Median $times.Window). Until Home is complete: first $($times[0].Live), median $(Get-Median $times.Live)."
$idle | Format-Table -AutoSize
