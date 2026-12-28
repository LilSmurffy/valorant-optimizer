<#
.SYNOPSIS
  Builds the portable ZIP, the installer, and their SHA-256 checksums. Publishes nothing online.
.DESCRIPTION
  Works in three steps, so that the files can be signed in between: Programs, then Packages, then Checksums. All does them one after the other.
.EXAMPLE
  .\build\Publish.ps1
.EXAMPLE
  .\build\Publish.ps1 -Release   # version without a suffix such as -alpha.1
#>
param([ValidateSet('x64', 'arm64')][string]$Architecture = 'x64', [switch]$Release, [switch]$SkipTests, [ValidateSet('All', 'Programs', 'Packages', 'Checksums')][string]$Step = 'All')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts'
$app = Join-Path $out "RemedyOs-$Architecture"

function Invoke-DotNet { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed (code $LASTEXITCODE)." } }

if ($Step -in 'All', 'Programs') {
    if (-not $SkipTests) { Invoke-DotNet test --project (Join-Path $root 'tests\RemedyOs.Tests') -c Release }
    if (Test-Path $app) { Remove-Item $app -Recurse }
    $common = '-c', 'Release', '-v', 'quiet', '-nologo', '-p:PublishReadyToRun=true', '-p:DebugType=none', "-p:ReleaseBuild=$($Release.IsPresent.ToString().ToLower())", '-o', $app
    # Both programs share one copy of .NET, so they must go to the same folder
    Invoke-DotNet publish (Join-Path $root 'src\RemedyOs.CLI') -r "win-$Architecture" --self-contained @common
    Invoke-DotNet publish (Join-Path $root 'src\RemedyOs.UI') -r "win-$Architecture" "-p:Platform=$Architecture" '-p:SelfContained=true' @common
    foreach ($file in 'LICENSE', 'THIRD_PARTY_NOTICES.md', 'CHANGELOG.md') { Copy-Item (Join-Path $root $file) $app }

    # Every package that is shipped comes with its licence and notices
    $packages = @{}
    foreach ($project in 'RemedyOs.CLI', 'RemedyOs.UI') {
        $assets = Get-Content (Join-Path $root "src\$project\obj\project.assets.json") -Raw | ConvertFrom-Json
        $cache = $assets.packageFolders.PSObject.Properties.Name | Select-Object -First 1
        foreach ($library in $assets.libraries.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' }) { $packages[$library.Name] = Join-Path $cache $library.Value.path }
    }
    $runtime = (Get-Content (Join-Path $app 'remedyos-cli.runtimeconfig.json') -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks[0]
    $packages["Microsoft.NETCore.App.Runtime/$($runtime.version)"] = Join-Path $cache "microsoft.netcore.app.runtime.win-$Architecture\$($runtime.version)"
    foreach ($name in $packages.Keys) {
        $texts = Get-ChildItem $packages[$name] -File | Where-Object Name -match '^(licen[sc]e|notice|third-?party-?notices)'
        if ($texts) { $to = New-Item -ItemType Directory -Force (Join-Path $app "licenses\$($name.Split('/')[0])"); $texts | Copy-Item -Destination $to }
    }
    # Some packages only name their licence. Its text is kept here
    Copy-Item (Join-Path $PSScriptRoot 'licenses\*') (Join-Path $app 'licenses') -Recurse -Force
    foreach ($name in $packages.Keys) { if (-not (Get-ChildItem (Join-Path $app "licenses\$($name.Split('/')[0])") -ErrorAction SilentlyContinue)) { Write-Host "No licence text: $name" } }
    if (-not (Test-Path (Join-Path $app 'licenses\Microsoft.NETCore.App.Runtime'))) { throw 'The licence of .NET is missing from the build.' }

    foreach ($needed in 'RemedyOs.exe', 'remedyos-cli.exe', 'RemedyOs.pri') { if (-not (Test-Path (Join-Path $app $needed))) { throw "$needed is missing from the build." } }
}

$version = (Get-Item (Join-Path $app 'RemedyOs.exe')).VersionInfo.ProductVersion
$zip = Join-Path $out "RemedyOs-$version-win-$Architecture-portable.zip"
$installer = Join-Path $out "RemedyOs-$version-win-$Architecture-setup.msi"

if ($Step -in 'All', 'Packages') {
    if (Test-Path $zip) { Remove-Item $zip }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, 'Optimal', $false)

    # The installer has the same files as the ZIP
    $images = Join-Path $out 'installer'
    $built = Join-Path $images $Architecture
    if (Test-Path $built) { Remove-Item $built -Recurse }
    & (Join-Path $PSScriptRoot 'installer\New-Images.ps1') -OutputFolder $images
    $isSigned = if ((Get-AuthenticodeSignature (Join-Path $app 'RemedyOs.exe')).Status -eq 'Valid') { 'yes' } else { 'no' }
    Invoke-DotNet build (Join-Path $PSScriptRoot 'installer\RemedyOs.Installer.wixproj') -c Release -v quiet -nologo '-p:RestoreLockedMode=true' "-p:InstallerPlatform=$Architecture" "-p:AppFolder=$app" "-p:Images=$images" "-p:IsSigned=$isSigned" "-p:ProductNumber=$($version.Split('-')[0])" "-p:FullVersion=$version" '-p:OutputName=setup' -o $built
    Copy-Item (Join-Path $built 'en-US\setup.msi') $installer -Force
}

if ($Step -in 'All', 'Checksums') {
    $lines = foreach ($file in $installer, $zip) {
        $hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLower()
        "$hash  $(Split-Path $file -Leaf)"
        Write-Host ('{0}  {1:N0} MB  {2}' -f (Split-Path $file -Leaf), ((Get-Item $file).Length / 1MB), $hash)
    }
    $lines | Set-Content (Join-Path $out "SHA256SUMS-$Architecture.txt") -Encoding ascii
}
