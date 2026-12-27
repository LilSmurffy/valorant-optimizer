<#
.SYNOPSIS
  Switches Smart App Control on, and looks what it lets RemedyOS do. Only on the throwaway PCs of GitHub, and only on Windows 11.
.DESCRIPTION
  An unsigned version cannot start there. Then the installer has to say so before it installs anything. A signed version has to work.
.PARAMETER Msi
  The installer to test.
.PARAMETER App
  The unpacked portable version.
#>
param([Parameter(Mandatory)][string]$Msi, [Parameter(Mandatory)][string]$App)
. (Join-Path $PSScriptRoot 'VmKit.ps1')
$Msi = (Resolve-Path $Msi).Path; $App = (Resolve-Path $App).Path; $target = Join-Path $env:ProgramFiles 'RemedyOs'
$isSigned = (Get-AuthenticodeSignature (Join-Path $App 'RemedyOs.exe')).Status -eq 'Valid'
function Start-Portable { try { & (Join-Path $App 'remedyos-cli.exe') --version 2>&1 | Out-Null; if ($LASTEXITCODE -eq 0) { 'starts' } else { "exit code $LASTEXITCODE" } } catch { $_.Exception.Message } }

Step 'Before: the portable version starts' { $is = Start-Portable; Assert ($is -eq 'starts') $is }
Step 'Smart App Control is switched on' {
    Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' VerifiedAndReputablePolicyState 1 -Type DWord
    & citool.exe --refresh --json | Out-Null; Start-Sleep 5; "        state: $((Get-MpComputerStatus).SmartAppControlState)"
}
if ($isSigned) {
    Step 'The signed version starts' { $is = Start-Portable; Assert ($is -eq 'starts') $is }
    Step 'The installer works, and what it installed starts' { Invoke-Msi '/i', "`"$Msi`""; & (Join-Path $target 'remedyos-cli.exe') --version; Assert ($LASTEXITCODE -eq 0) 'It does not start.'; Invoke-Msi '/x', @(Get-InstalledEntry)[0].PSChildName }
} else {
    Step 'Windows does not let the unsigned version start, and writes down why' {
        $is = Start-Portable; "        $is"; Assert ($is -ne 'starts') 'It starts. Then the documents and the check of the installer are out of date.'
        # The same question as in the user guide
        for ($i = 0; $i -lt 10; $i++) {
            $all = @(Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-CodeIntegrity/Operational'; Id = 3033, 3077 } -MaxEvents 50 -ErrorAction SilentlyContinue); if ($all) { break }; Start-Sleep 2
        }
        if (-not $all) { $log = Get-WinEvent -ListLog 'Microsoft-Windows-CodeIntegrity/Operational'; "        the log is on: $($log.IsEnabled), $($log.RecordCount) entries, the last: $((Get-WinEvent -LogName $log.LogName -MaxEvents 8 -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Id) at $($_.TimeCreated.ToString('HH:mm:ss'))" }) -join ', ')" }
        $events = @($all | Where-Object { $_.Message -match 'remedyos' }); "        $($all.Count) entries, $($events.Count) about RemedyOS"; if ($events) { "        $($events[0].Id): $($events[0].Message -replace '\s+', ' ')" } elseif ($all) { "        $($all[0].Id): $($all[0].Message -replace '\s+', ' ')" }
        Assert $events.Count 'There is no entry in the CodeIntegrity log, which the user guide mentions.'
    }
    Step 'The installer says so, and installs nothing' {
        Invoke-Msi @('/i', "`"$Msi`"") 1603; Assert (-not (Test-Path $target) -and -not (Get-InstalledEntry)) 'It installed something.'
        $log = Get-Content (Join-Path $env:RUNNER_TEMP 'msi.log') -Raw; Assert ($log -match 'Smart App Control is on') 'It does not say why.'
    }
}
Complete-Test
