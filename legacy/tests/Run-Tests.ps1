<#
  Checks the tweak rules against made-up PCs, and the save/restore code against a
  throwaway registry key. Changes no real setting and needs no administrator rights.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. (Join-Path $root 'lib\Engine.ps1')
$config = Get-Content -LiteralPath (Join-Path $root 'tweaks.json') -Raw | ConvertFrom-Json
$script:failed = 0

function Assert-Equal($Name, $Want, $Got) {
    if ("$Want" -eq "$Got") { "  pass  $Name" } else { $script:failed++; "  FAIL  $Name`n        wanted: $Want`n        got:    $Got" }
}
function New-Pc([hashtable]$With) {
    $pc = @{ Laptop = $false; IntelHybrid = $false; TwoGpus = $false; ValorantExe = 'D:\Games\VALORANT.exe'; SameUser = $true }
    foreach ($k in $With.Keys) { $pc[$k] = $With[$k] }
    [pscustomobject]$pc
}
function Get-Fits($Pc) { ($config.tweaks | ForEach-Object { "$($_.id)=$((Get-Decision $_ $Pc).Fit)" }) -join ' ' }

'tweaks.json'
Assert-Equal 'ids are unique' $config.tweaks.Count @($config.tweaks.id | Select-Object -Unique).Count
$guids = @($config.tweaks | Where-Object type -eq 'power' | ForEach-Object { $_.settings } | ForEach-Object { $_.subgroup; $_.setting })
Assert-Equal 'power ids are valid' 0 @($guids | Where-Object { $_ -notmatch "^$($script:Guid)$" }).Count
Assert-Equal 'scripts are ASCII only' 0 @(Get-ChildItem $root -Recurse -Include *.ps1, *.cmd | Where-Object { [IO.File]::ReadAllText($_.FullName) -match '[^\x00-\x7F]' }).Count

'Rules on made-up PCs'
Assert-Equal 'Intel hybrid laptop with two GPUs' 'cpu-idle=recommended p-cores-awake=recommended pcie-full-speed=recommended game-first=recommended use-fast-gpu=recommended no-background-recording=recommended game-mode=recommended' (Get-Fits (New-Pc @{ Laptop = $true; IntelHybrid = $true; TwoGpus = $true }))
Assert-Equal 'AMD desktop, one GPU (core parking must stay alone)' 'cpu-idle=optional p-cores-awake=skip pcie-full-speed=recommended game-first=recommended use-fast-gpu=skip no-background-recording=recommended game-mode=recommended' (Get-Fits (New-Pc @{}))
Assert-Equal 'Intel hybrid desktop' 'cpu-idle=optional p-cores-awake=optional pcie-full-speed=recommended game-first=recommended use-fast-gpu=skip no-background-recording=recommended game-mode=recommended' (Get-Fits (New-Pc @{ IntelHybrid = $true }))
Assert-Equal 'Laptop with built-in graphics only' 'cpu-idle=recommended p-cores-awake=skip pcie-full-speed=recommended game-first=recommended use-fast-gpu=skip no-background-recording=recommended game-mode=recommended' (Get-Fits (New-Pc @{ Laptop = $true }))
Assert-Equal 'Valorant not installed' 'skip' (Get-Decision ($config.tweaks | Where-Object id -eq 'use-fast-gpu') (New-Pc @{ TwoGpus = $true; ValorantExe = $null })).Fit
Assert-Equal 'Admin window of a different user skips per-user tweaks' 'skip' (Get-Decision ($config.tweaks | Where-Object id -eq 'game-mode') (New-Pc @{ SameUser = $false })).Fit

'Values already fine are left alone'
$sched = $config.tweaks | Where-Object id -eq 'game-first'
Assert-Equal 'Windows default 2 is fine' $true (Test-RegOk $sched 2)
Assert-Equal 'background services 24 is not' $false (Test-RegOk $sched 24)
Assert-Equal 'missing recording value is fine' $true (Test-RegOk ($config.tweaks | Where-Object id -eq 'no-background-recording') $null)

'Save and restore (throwaway key)'
$box = 'HKCU:\Software\ValorantOptimizerTest'
$script:StateKey = "$box\State"
try {
    New-Item -Path "$box\Data" -Force | Out-Null
    Set-RegValue "$box\Data" 'number' 24 'DWord'
    Set-RegValue "$box\Data" 'C:\Games [EU]\game.exe' 'SwapEffectUpgradeEnable=1;GpuPreference=1;' 'String'
    $rows = @(
        @{ type = 'registry'; path = "$box\Data"; key = 'number'; valueType = 'DWord'; value = 38 }
        @{ type = 'registry'; path = "$box\Data"; key = 'missing'; valueType = 'DWord'; value = 1 }
        @{ type = 'registry'; path = "$box\Data"; key = 'C:\Games [EU]\game.exe'; valueType = 'String'; value = 'GpuPreference=2;'; merge = 'GpuPreference=\d+;' }
    ) | ForEach-Object { [pscustomobject]@{ Tweak = [pscustomobject]$_ } }
    function Read-Box { "$(Get-RegValue "$box\Data" 'number')|$(Get-RegValue "$box\Data" 'missing')|$(Get-RegValue "$box\Data" 'C:\Games [EU]\game.exe')" }
    $before = Read-Box
    $plan = Get-ActivePlan
    Invoke-Apply $rows
    Assert-Equal 'apply sets values and keeps other GPU options' '38|1|SwapEffectUpgradeEnable=1;GpuPreference=2;' (Read-Box)
    Invoke-Apply $rows
    Assert-Equal 'second apply keeps the true original' 24 ((Get-State).registry | Where-Object key -eq 'number').original
    Invoke-Apply $rows[0]
    Assert-Equal 'dropped tweaks go back' '38||SwapEffectUpgradeEnable=1;GpuPreference=1;' (Read-Box)
    [void](Invoke-Undo)
    Assert-Equal 'undo restores everything' $before (Read-Box)
    Assert-Equal 'undo clears the saved state' $true ($null -eq (Get-State))
    Assert-Equal 'power plan was not touched' $plan (Get-ActivePlan)
}
finally { if (Test-Path $box) { Remove-Item $box -Recurse } }

if ($script:failed) { "`n$($script:failed) test(s) failed."; exit 1 }
"`nAll tests passed."
