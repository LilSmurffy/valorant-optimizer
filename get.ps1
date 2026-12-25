# Downloads the newest Valorant Optimizer release from GitHub and starts it.
# Menu:    irm https://raw.githubusercontent.com/LilSmurffy/valorant-optimizer/main/get.ps1 | iex
# Options: & ([scriptblock]::Create((irm https://raw.githubusercontent.com/LilSmurffy/valorant-optimizer/main/get.ps1))) -Action Check
param(
    [string]$Action = 'Menu',
    [string]$Only,
    [switch]$Yes,
    [string]$Source = 'https://github.com/LilSmurffy/valorant-optimizer/releases/latest/download/Valorant-Optimizer.zip'
)
& {
    # Runs in its own scope so nothing here changes the PowerShell window it was pasted into
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    $zip = Join-Path ([IO.Path]::GetTempPath()) "Valorant-Optimizer-$([guid]::NewGuid()).zip"
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        Write-Host 'Downloading the newest Valorant Optimizer...'
        Invoke-WebRequest -Uri $Source -OutFile $zip -UseBasicParsing
        Expand-Archive -LiteralPath $zip -DestinationPath $env:LOCALAPPDATA -Force   # the ZIP holds one folder: Valorant-Optimizer
        $list = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $env:LOCALAPPDATA 'Valorant-Optimizer\Valorant-Optimizer.ps1'), '-Action', $Action)
        if ($Only) { $list += '-Only', $Only }
        if ($Yes) { $list += '-Yes' }
        & powershell.exe @list
    }
    catch { Write-Host "Problem: $($_.Exception.Message)" -ForegroundColor Red }
    finally { if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip } }
}
