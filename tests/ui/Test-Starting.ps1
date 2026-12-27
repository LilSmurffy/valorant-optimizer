<#
.SYNOPSIS
  Starts the app in good and in bad conditions, and checks that it never fails without a word. In the sandbox.
.DESCRIPTION
  The bad conditions: the start before did not finish, and a file of the app is missing, as after a half unpacked ZIP file. For that the
  app is copied to a temporary folder. Start it through Run-Tests.ps1 -Tests Starting.
#>
param([string]$Exe = (Join-Path $PSScriptRoot '..\..\src\RemedyOs.UI\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\RemedyOs.exe'))
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestKit.ps1')
$Exe = (Resolve-Path $Exe).Path
$startLog = Join-Path $script:Data 'Logs\startup.log'

Step 'A normal start is written down up to the end, without the name of the account' {
    Start-App $Exe; [void](Wait-For { (Get-Content $startLog -Raw) -match 'ms  ready' } 'the end of the start in the log')
    $text = Get-Content $startLog -Raw
    foreach ($part in 'libraries for the window loaded', 'look of the app loaded', 'parts of the app ready', 'window made') { Assert $text.Contains($part) "'$part' is not in the start-up log." }
    Assert ($text -notmatch "\b$([regex]::Escape($env:USERNAME))\b") 'The name of the account is in the log.'
    Assert (-not (Get-Texts | Where-Object { $_ -like '*did not finish*' })) 'It warns although nothing happened.'
    $text.Trim() -split "`r?`n" | ForEach-Object { "        $_" }
    Stop-App
}
Step 'After a start that did not finish, the next one says so' {
    '=== 2026-01-01 00:00:00  RemedyOS 4.0.0 X64, Windows 10.0.26100.0, portable, sandbox, process 1', '   120 ms  libraries for the window loaded' | Set-Content $startLog
    Start-App $Exe; Wait-Text 'The last start did not finish'; Wait-Text '*libraries for the window loaded*'
    Stop-App
}
Step 'With a missing file it says that it could not start, and ends' {
    $broken = Join-Path $script:Data 'Broken'; Copy-Item (Split-Path $Exe) $broken -Recurse; Remove-Item (Join-Path $broken 'RemedyOs.pri')
    $script:Stopped = $true   # it is meant to end
    $script:App = Start-Process (Join-Path $broken 'RemedyOs.exe') -ArgumentList '--sandbox' -PassThru; [void]$script:App.Handle
    $window = Wait-For { $script:App.Refresh(); if ($script:App.HasExited) { throw 'It ended without a word.' }; if ($script:App.MainWindowHandle -ne 0) { $script:Ae::FromHandle($script:App.MainWindowHandle) } } 'the message'
    Assert ($window.Current.Name -eq 'RemedyOS could not start') "A window with the title '$($window.Current.Name)'."
    $says = [WindowShot]::MessageOf($script:App.MainWindowHandle); "        $($says -replace '\s+', ' ')"
    Assert ($says -like '*RemedyOs.pri*' -and $says -like '*startup.log*' -and $says -like '*Nothing in Windows was changed*') 'The message does not help.'
    Assert ((Get-Content $startLog -Raw) -match 'FAILED: ') 'The failure is not in the log.'
    [void]$script:App.CloseMainWindow()
    Assert ($script:App.WaitForExit(8000)) 'It did not end.'; Assert ($script:App.ExitCode -eq 1) "Exit code $($script:App.ExitCode)."
}
if (-not $script:App.HasExited) { Remove-App }
Remove-Item $script:Data -Recurse -Force -ErrorAction SilentlyContinue
if ($script:Failed) { "`n$($script:Failed) of $($script:Steps) steps failed."; exit 1 }
"`nAll steps passed."; exit 0
