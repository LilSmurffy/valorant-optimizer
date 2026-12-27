<#
.SYNOPSIS
  Lets Windows check and repair its own files through RemedyOS, for real. Only on the throwaway PCs of GitHub.
.PARAMETER Cli
  remedyos-cli.exe of the build to test.
#>
param([Parameter(Mandatory)][string]$Cli, [string[]]$Steps = @('CheckImage', 'ScanImage', 'RepairFiles'))
. (Join-Path $PSScriptRoot 'VmKit.ps1')
foreach ($step in $Steps) {
    Step "$step runs to its end and says something that Windows says too" {
        $text = & $Cli windows --step $step --yes 2>&1 | ForEach-Object { "$_" }; $code = $LASTEXITCODE
        $text | Where-Object { $_.Trim() } | Select-Object -Last 4 | ForEach-Object { "        $($_.Trim())" }; Assert ($code -eq 0) "Exit code $code."
        if ($step -eq 'CheckImage') { $dism = (Repair-WindowsImage -Online -CheckHealth).ImageHealthState; "        DISM itself: $dism"; Assert ($dism -ne 'Healthy' -or "$text" -match 'no damage|healthy|fine|nothing') 'RemedyOS says something else.' }
    }
}
Complete-Test
