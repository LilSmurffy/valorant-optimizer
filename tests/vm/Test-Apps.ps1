<#
.SYNOPSIS
  Installs, updates and removes real apps with the App Center of RemedyOS, and looks in Windows whether that is true.
.DESCRIPTION
  The apps stand for the kinds there are: an installer for everybody, one that only installs for the user, and one that is only a program in
  a folder. Older versions are put there first with winget itself, so that there is something to update. Only on the throwaway PCs of GitHub.
.PARAMETER Cli
  remedyos-cli.exe of the build to test.
#>
param([Parameter(Mandatory)][string]$Cli)
. (Join-Path $PSScriptRoot 'VmKit.ps1')
$winget = (Get-Command winget.exe -ErrorAction SilentlyContinue).Source
Step 'Windows Package Manager is there' {
    $status = Invoke-Cli $Cli @('apps', 'status'); "        $($status.Condition) $($status.Version) $($status.Message)"; Assert $status.IsReady "It is not ready: $($status.Message)"
}
if ($script:Failed) { Complete-Test }

# Id, how Windows calls it, and an older version to start with
$apps = @(
    @{ Id = '7zip.7zip'; Name = '7-Zip*'; Kind = 'for everybody' }
    @{ Id = 'Notepad++.Notepad++'; Name = 'Notepad++*'; Kind = 'for everybody' }
    @{ Id = 'jqlang.jq'; Name = 'jq*'; Kind = 'only a program' }
)
function Get-Version([string]$Name) { (Get-InstalledEntry $Name | Select-Object -First 1).DisplayVersion }
function Get-Job([object[]]$Jobs, [string]$Id) { $Jobs | Where-Object Id -EQ $Id | Select-Object -First 1 }

foreach ($app in $apps) { foreach ($e in Get-InstalledEntry $app.Name) { "  was here before: $($e.DisplayName) $($e.DisplayVersion)" } }
# This account never had an app of its own. Windows Package Manager then does not notice when one is removed, but RemedyOS has to
$jq = $apps[2]; "  this account has its own list of programs: $(Test-Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall')"
Step "$($jq.Id) ($($jq.Kind)): RemedyOS installs and removes it as the first app of this account" {
    $job = Get-Job (Invoke-Cli $Cli @('apps', 'install', $jq.Id, '--yes')) $jq.Id; Assert ($job.End -eq 'Done') "$($job.End): $($job.Message) $($job.Code)"; Assert (Get-InstalledEntry $jq.Name) 'It is not in Windows.'
    $seen = @(Invoke-Cli $Cli @('apps', 'installed', '--online')) | Where-Object Id -EQ $jq.Id; Assert $seen 'RemedyOS does not list it.'; "        $($seen.LocalId)"
    $job = Get-Job (Invoke-Cli $Cli @('apps', 'remove', $jq.Id, '--yes')) $jq.Id; Assert ($job.End -eq 'Done') "$($job.End): $($job.Message) $($job.Code)"; Assert (-not (Get-InstalledEntry $jq.Name)) 'Windows still lists it.'
    Assert ($jq.Id -notin @(Invoke-Cli $Cli @('apps', 'installed', '--online')).Id) 'RemedyOS still lists it.'
}
# From its next start on, Windows Package Manager watches this list. It ends by itself when nobody asks for a while
for ($i = 0; $i -lt 60 -and (Get-Process WindowsPackageManagerServer* -ErrorAction SilentlyContinue); $i++) { Start-Sleep 5 }
foreach ($app in $apps) {
    Step "$($app.Id) ($($app.Kind)): the older version is put there with winget, and RemedyOS updates it" {
        if (Get-InstalledEntry $app.Name) { [void](& $winget uninstall --id $app.Id --exact --silent --accept-source-agreements 2>&1) }
        $all = @(& $winget show --id $app.Id --exact --versions --accept-source-agreements 2>&1 | ForEach-Object { "$_".Trim() } | Where-Object { $_ -match '^\d+(\.\d+)*$' })
        Assert ($all.Count -ge 2) "winget knows only $($all.Count) versions."
        $old = $all[1]; $output = & $winget install --id $app.Id --exact --version $old --silent --accept-package-agreements --accept-source-agreements 2>&1
        $was = Get-Version $app.Name; Assert $was "winget did not install ${old}: $(($output | Select-Object -Last 3) -join ' ')"
        $updates = @(Invoke-Cli $Cli @('apps', 'updates')); Assert ($app.Id -in $updates.Id) "RemedyOS does not see the update from $was. It sees: $($updates.Id -join ', ')"
        $job = Get-Job (Invoke-Cli $Cli @('apps', 'update', $app.Id, '--yes')) $app.Id; Assert ($job.End -eq 'Done') "$($job.End): $($job.Message) $($job.Code)"
        $now = Get-Version $app.Name; "        $was, then $now"; Assert ($now -and [version]($now -replace '[^\d.]') -gt [version]($was -replace '[^\d.]')) "Windows says $now."
    }
    Step "$($app.Id): RemedyOS removes it, and it is gone from Windows" {
        $job = Get-Job (Invoke-Cli $Cli @('apps', 'remove', $app.Id, '--yes')) $app.Id; Assert ($job.End -eq 'Done') "$($job.End): $($job.Message) $($job.Code)"
        for ($i = 0; $i -lt 20 -and (Get-InstalledEntry $app.Name); $i++) { Start-Sleep 1 }; Assert (-not (Get-InstalledEntry $app.Name)) 'Windows still lists it.'
    }
}
Step 'Two apps are installed one after the other in one go' {
    $jobs = @(Invoke-Cli $Cli @('apps', 'install', '7zip.7zip', 'Notepad++.Notepad++', '--yes'))
    foreach ($app in $apps[0..1]) { $job = Get-Job $jobs $app.Id; Assert ($job.End -eq 'Done') "$($app.Id): $($job.End): $($job.Message) $($job.Code)"; Assert (Get-InstalledEntry $app.Name) "$($app.Id) is not in Windows."; "        $($app.Id) $(Get-Version $app.Name)" }
    Assert (Test-Path (Join-Path $env:ProgramFiles '7-Zip\7z.exe')) 'The program itself is not there.'
}
Step 'They show up as installed, and in an exported list that can be read again' {
    $here = @(Invoke-Cli $Cli @('apps', 'installed', '--online')); foreach ($app in $apps[0..1]) { Assert ($app.Id -in $here.Id) "$($app.Id) is not listed." }
    $file = Join-Path $env:RUNNER_TEMP 'my-apps.json'; $text = & $Cli apps export 7zip.7zip Notepad++.Notepad++ --file $file 2>&1; if (-not (Test-Path $file)) { $file = (Get-ChildItem (Split-Path $file), . -Filter '*.json' | Sort-Object LastWriteTime | Select-Object -Last 1).FullName; "        $text" }
    $preview = & $Cli apps preview --file $file 2>&1; Assert ("$preview" -match '7-Zip' -and "$preview" -match 'Notepad') "The list says: $preview"
}
Step 'An app that does not exist fails with a reason, and nothing else' {
    $out = (& $Cli apps install LilSmurffy.DoesNotExist --yes 2>&1 | ForEach-Object { "$_" }) -join ' '; Assert ($LASTEXITCODE -ne 0) 'It says that it worked.'; "        $out"
}
Step 'Both are removed again' {
    $jobs = @(Invoke-Cli $Cli @('apps', 'remove', '7zip.7zip', 'Notepad++.Notepad++', '--yes'))
    foreach ($app in $apps[0..1]) { $job = Get-Job $jobs $app.Id; Assert ($job.End -eq 'Done') "$($app.Id): $($job.End): $($job.Message) $($job.Code)" }
    Start-Sleep 5; foreach ($app in $apps[0..1]) { Assert (-not (Get-InstalledEntry $app.Name)) "$($app.Id) is still there." }
}
Complete-Test
