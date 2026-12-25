<#
.SYNOPSIS
  Builds the portable ZIP and its SHA-256 checksum. Publishes nothing online.
.EXAMPLE
  .\build\Publish.ps1
.EXAMPLE
  .\build\Publish.ps1 -Release   # version without the -alpha suffix
#>
param([ValidateSet('x64', 'arm64')][string]$Architecture = 'x64', [switch]$Release, [switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts'
$app = Join-Path $out "WinPulse-$Architecture"

function Invoke-DotNet { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed (code $LASTEXITCODE)." } }

if (-not $SkipTests) { Invoke-DotNet test --project (Join-Path $root 'tests\WinPulse.Tests') -c Release }
if (Test-Path $app) { Remove-Item $app -Recurse }
$common = '-c', 'Release', '-v', 'quiet', '-nologo', '-p:PublishReadyToRun=true', '-p:DebugType=none', "-p:ReleaseBuild=$($Release.IsPresent.ToString().ToLower())", '-o', $app
# Both programs share one copy of .NET, so they must go to the same folder
Invoke-DotNet publish (Join-Path $root 'src\WinPulse.CLI') -r "win-$Architecture" --self-contained @common
Invoke-DotNet publish (Join-Path $root 'src\WinPulse.UI') -r "win-$Architecture" "-p:Platform=$Architecture" -p:SelfContained=true @common
foreach ($file in 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'README.md') { $path = Join-Path $root $file; if (Test-Path $path) { Copy-Item $path $app } }
foreach ($needed in 'WinPulse.exe', 'winpulse-cli.exe', 'WinPulse.pri') { if (-not (Test-Path (Join-Path $app $needed))) { throw "$needed is missing from the build." } }

$version = (Get-Item (Join-Path $app 'WinPulse.exe')).VersionInfo.ProductVersion
$zip = Join-Path $out "WinPulse-$version-win-$Architecture-portable.zip"
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, 'Optimal', $false)
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
"$hash  $(Split-Path $zip -Leaf)" | Set-Content (Join-Path $out "SHA256SUMS-$Architecture.txt") -Encoding ascii
'{0}  {1:N0} MB  {2}' -f (Split-Path $zip -Leaf), ((Get-Item $zip).Length / 1MB), $hash
