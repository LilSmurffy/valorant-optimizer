<#
.SYNOPSIS
  Puts a current Windows Package Manager on a throwaway PC of GitHub, the way Microsoft describes it. Those PCs have none, or an old one.
#>
. (Join-Path $PSScriptRoot 'VmKit.ps1')
function Show-Now([string]$When) {
    $package = Get-AppxPackage Microsoft.DesktopAppInstaller | Sort-Object Version | Select-Object -Last 1
    "$When`: App Installer $(if ($package) { $package.Version } else { 'is not there' }), winget $(if (Get-Command winget.exe -ErrorAction SilentlyContinue) { winget.exe --version } else { 'is not there' })"
}
Show-Now 'Before'
$ProgressPreference = 'SilentlyContinue'
[void](Install-PackageProvider NuGet -MinimumVersion 2.8.5.201 -Force); Set-PSRepository PSGallery -InstallationPolicy Trusted
Install-Module Microsoft.WinGet.Client -Force -Scope AllUsers
Import-Module Microsoft.WinGet.Client
try { Repair-WinGetPackageManager -Latest -Force -Verbose 4>&1 | Select-Object -Last 5 | ForEach-Object { "  $_" } } catch { "  $($_.Exception.Message)" }
for ($i = 0; $i -lt 30 -and -not (Get-Command winget.exe -ErrorAction SilentlyContinue); $i++) { Start-Sleep 2 }
Show-Now 'Now'
Assert (Get-Command winget.exe -ErrorAction SilentlyContinue) 'There is still no winget.'
winget.exe source update --name winget --accept-source-agreements 2>&1 | Select-Object -Last 2
exit 0
