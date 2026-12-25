<#
.SYNOPSIS
  Publishes the version in tweaks.json to GitHub: tests, commit, tag, push, release with ZIP.
.DESCRIPTION
  Everything in this folder becomes public. Raise "version" in tweaks.json first.
.EXAMPLE
  .\tools\Publish.ps1 -Message "New laptop tweak"
#>
param([Parameter(Mandatory)][string]$Message)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = (Get-Content -LiteralPath (Join-Path $root 'tweaks.json') -Raw | ConvertFrom-Json).version
$tag = "v$version"

function Invoke-Tool {
    $ErrorActionPreference = 'Continue'   # git writes normal progress to the error stream
    $exe, $rest = $args
    & $exe @rest
    if ($LASTEXITCODE -ne 0) { throw "$exe $($rest -join ' ') failed (code $LASTEXITCODE)." }
}

if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'The version in tweaks.json must look like 2.1.0.' }
foreach ($tool in 'git', 'gh') { if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool is not installed." } }
Push-Location $root
try {
    if (git tag --list $tag) { throw "$tag was already published. Raise the version in tweaks.json." }
    Invoke-Tool powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tests\Run-Tests.ps1')
    Invoke-Tool git add -A
    if (git status --porcelain) { Invoke-Tool git commit -q -m "Version ${version}: $Message" }
    Invoke-Tool git push -u origin main
    Invoke-Tool git tag $tag
    Invoke-Tool git push origin $tag

    $zip = Join-Path ([IO.Path]::GetTempPath()) 'Valorant-Optimizer.zip'
    Invoke-Tool git archive --format=zip --prefix=Valorant-Optimizer/ -o $zip $tag
    Invoke-Tool gh release create $tag $zip --title "Valorant Optimizer $version" --notes $Message
    Remove-Item -LiteralPath $zip
    "Published $tag."
}
finally { Pop-Location }
