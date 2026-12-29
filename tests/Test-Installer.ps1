<#
.SYNOPSIS
  Tests the installer. Without -Install it only reads the file and unpacks it to a temporary folder. Windows stays as it is.
.DESCRIPTION
  With -Install it installs RemedyOs for real, starts it in the sandbox, repairs it, updates it, removes it, and checks
  that nothing is left. Use that on a test PC, or ask the owner first. It needs administrator rights.
.PARAMETER Msi
  The installer to test.
.PARAMETER App
  The folder the installer was made from. The default is the one next to the installer.
.PARAMETER Newer
  Only with -Install: a second installer with a higher version. It must replace the first one, and the first one must not replace it.
#>
param([Parameter(Mandatory)][string]$Msi, [string]$App, [switch]$Install, [string]$Newer)
$ErrorActionPreference = 'Stop'
$Msi = (Resolve-Path $Msi).Path
$architecture = if ($Msi -like '*-arm64-*') { 'arm64' } else { 'x64' }
if (-not $App) { $App = Join-Path (Split-Path $Msi) "RemedyOs-$architecture" }
$App = (Resolve-Path $App).Path
$temp = Join-Path ([IO.Path]::GetTempPath()) "RemedyOs-installer-test-$PID"
$script:failed = 0

function Assert($Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
function Step([string]$Name, [scriptblock]$Do) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try { & $Do; '  pass  {0} ({1:N1} s)' -f $Name, $clock.Elapsed.TotalSeconds }
    catch { $script:failed++; "  FAIL  $Name"; "        $($_.Exception.Message)" }
}
function Read-Table([string]$Query, [int]$Columns) {
    $installer = New-Object -ComObject WindowsInstaller.Installer
    $call = { param($Object, $Name, $How, $Arguments) $Object.GetType().InvokeMember($Name, $How, $null, $Object, $Arguments) }
    $database = & $call $installer 'OpenDatabase' 'InvokeMethod' @($Msi, 0)
    try {
        $view = & $call $database 'OpenView' 'InvokeMethod' @($Query)
        [void](& $call $view 'Execute' 'InvokeMethod' $null)
        while ($record = & $call $view 'Fetch' 'InvokeMethod' $null) { , @(1..$Columns | ForEach-Object { & $call $record 'StringData' 'GetProperty' @([int]$_) }) }
        [void](& $call $view 'Close' 'InvokeMethod' $null)
    }
    finally { foreach ($o in $view, $database, $installer) { if ($o) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($o) } } }
}
function Get-Hashes([string]$Folder) {
    $all = @{}
    Get-ChildItem $Folder -Recurse -File | ForEach-Object { $all[$_.FullName.Substring($Folder.Length).TrimStart('\')] = (Get-FileHash $_.FullName).Hash }
    $all
}
function Compare-Folder([string]$Folder) {
    $is = Get-Hashes $Folder; $should = Get-Hashes $App
    $wrong = @($should.Keys | Where-Object { $is[$_] -ne $should[$_] }) + @($is.Keys | Where-Object { -not $should.ContainsKey($_) })
    Assert (-not $wrong) "$($wrong.Count) files are different, for example $($wrong[0])."
    Assert ($is.Count -gt 100) 'There are hardly any files.'
}
function Invoke-Installer([string[]]$Options, [int]$Expected = 0) {
    # 1618: Windows runs only one installer at a time, and another one is busy
    for ($try = 0; $try -eq 0 -or ($process.ExitCode -eq 1618 -and $try -lt 12); $try++) {
        if ($try) { Start-Sleep 5 }
        $process = Start-Process msiexec.exe -ArgumentList ($Options + '/qn', '/norestart', '/l*v', "`"$temp\log.txt`"") -PassThru -Wait
    }
    if ($process.ExitCode -ne $Expected) { throw "Windows Installer ended with $($process.ExitCode) instead of $Expected. $((Get-Content "$temp\log.txt" | Select-String 'value 3|error \d{4}' | Select-Object -First 3) -join ' ')" }
}

New-Item -ItemType Directory -Force $temp | Out-Null
try {
    $properties = @{}; Read-Table 'SELECT `Property`, `Value` FROM `Property`' 2 | ForEach-Object { $properties[$_[0]] = $_[1] }
    $tables = @(Read-Table 'SELECT `Name` FROM `_Tables`' 1 | ForEach-Object { $_[0] })

    Step 'Name, version and update code are right' {
        $version = (Get-Item (Join-Path $App 'RemedyOs.exe')).VersionInfo.ProductVersion
        Assert ($properties.ProductName -eq 'RemedyOs' -and $properties.Manufacturer -eq 'LilSmurffy') 'Wrong name.'
        Assert ($properties.ProductVersion -eq $version.Split('-')[0]) "Version $($properties.ProductVersion) instead of $version."
        Assert ((Get-Content (Join-Path $PSScriptRoot '..\build\installer\Package.wxs') -Raw).Contains($properties.UpgradeCode.Trim('{}'))) 'The update code changed. Older versions would stay installed next to this one.'
        Assert ($properties.ALLUSERS -eq '1') 'It does not install for all users.'
    }
    Step 'It installs files and one shortcut, and nothing else' {
        # Only actions that set a property or show a message. Everything else would run code with administrator rights
        $actions = if ($tables -contains 'CustomAction') { @(Read-Table 'SELECT `Action`, `Type` FROM `CustomAction`' 2 | Where-Object { ([int]$_[1] -band 63) -notin 19, 35, 51 }) }
        Assert (-not $actions) "It would run code: $(($actions | ForEach-Object { $_[0] }) -join ', ')"
        $unwanted = @('ServiceInstall', 'ServiceControl', 'Registry', 'RemoveRegistry', 'Environment', 'IniFile', 'RemoveFile' | Where-Object { $tables -contains $_ -and @(Read-Table "SELECT * FROM ``$_``" 1).Count })
        Assert (-not $unwanted) "Unexpected content: $($unwanted -join ', ')"
        $shortcuts = @(Read-Table 'SELECT `Name`, `Directory_` FROM `Shortcut`' 2)
        Assert ($shortcuts.Count -eq 1 -and $shortcuts[0][1] -eq 'ProgramMenuFolder') 'There must be one shortcut, in the Start menu.'
    }
    Step 'Every file in it is the same as in the portable version' {
        Invoke-Installer '/a', "`"$Msi`"", "TARGETDIR=`"$temp\files`""
        $root = (Get-ChildItem "$temp\files" -Recurse -Filter RemedyOs.exe | Select-Object -First 1).DirectoryName
        Compare-Folder $root
    }

    if ($Install) {
        # The screen of these PCs is so small that RemedyOS folds its menu, and the window tests need it open
        if ($env:GITHUB_ACTIONS -eq 'true') { & (Join-Path $PSScriptRoot 'vm\Set-Screen.ps1') }
        $target = Join-Path $env:ProgramFiles 'RemedyOs'
        $shortcut = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'RemedyOs.lnk'
        function Get-Entry { @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -eq 'RemedyOs' }) }
        # What must be the same before and after: saved originals, preferences, and everything that starts by itself
        function Get-Untouched {
            $keys = 'HKLM:\SOFTWARE\RemedyOs', 'HKCU:\Software\RemedyOs', 'HKLM:\SOFTWARE\ValorantOptimizer', 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
            @(foreach ($key in $keys) { if (Test-Path $key) { @(Get-Item $key) + @(Get-ChildItem $key -Recurse) | ForEach-Object { $k = $_; "$k"; $k.GetValueNames() | ForEach-Object { "$k $_ = $($k.GetValue($_))" } } } }
                Get-ChildItem (Join-Path $env:LOCALAPPDATA 'LilSmurffy\RemedyOs') -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { "$($_.FullName) $($_.Length)" }
                Get-Service | Where-Object Name -like '*Remedy*' | ForEach-Object Name
                Get-ScheduledTask | Where-Object TaskName -like '*Remedy*' | ForEach-Object TaskName) -join "`n"
        }
        Assert (-not @(Get-Entry).Count -and -not (Test-Path $target)) 'RemedyOs is installed on this PC already. This test would remove it.'
        $marker = $env:GITHUB_ACTIONS -eq 'true' -and -not (Test-Path 'HKLM:\SOFTWARE\RemedyOs')
        if ($marker) { New-Item 'HKLM:\SOFTWARE\RemedyOs' -Force | Set-ItemProperty -Name InstallerTest -Value 'must stay' }
        $before = Get-Untouched

        Step 'It installs' { Invoke-Installer '/i', "`"$Msi`""; Compare-Folder $target }
        Step 'Only administrators can write to its folder' {
            $write = [Security.AccessControl.FileSystemRights]'WriteData, AppendData, Delete, ChangePermissions, TakeOwnership'
            foreach ($file in $target, "$target\RemedyOs.exe", "$target\remedyos-cli.exe") {
                $open = (Get-Acl $file).Access | Where-Object { $_.AccessControlType -eq 'Allow' -and ($_.FileSystemRights -band $write) -and -not ($_.PropagationFlags -band 2) } |
                    ForEach-Object { $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value } | Where-Object { $_ -notin 'S-1-5-18', 'S-1-5-32-544' -and $_ -notlike 'S-1-5-80-*' }
                Assert (-not $open) "$file can be changed by $($open -join ', ')."
            }
        }
        Step 'It is in the Start menu and in the list of installed apps' {
            Assert (Test-Path $shortcut) 'The shortcut is missing.'
            $entry = @(Get-Entry)
            Assert ($entry.Count -eq 1 -and $entry[0].Publisher -eq 'LilSmurffy' -and $entry[0].DisplayVersion -eq $properties.ProductVersion) 'The entry is missing or wrong.'
        }
        Step 'The installed app works' {
            $output = & (Join-Path $PSScriptRoot 'ui\Run-Tests.ps1') -Exe "$target\RemedyOs.exe" -Tests Basics
            $isFine = ($output -match 'All steps passed') -and -not ($output -match '  FAIL  ')
            if (-not $isFine) { $output }   # all of it, because what comes after the failed step may explain it
            Assert $isFine 'See the output above.'
        }
        Step 'Repairing brings back a missing file' {
            Remove-Item "$target\CHANGELOG.md"
            Invoke-Installer '/fomus', "`"$Msi`""; Compare-Folder $target
        }
        if ($Newer) {
            Step 'A newer version replaces it, and the old one cannot come back' {
                Invoke-Installer '/i', "`"$((Resolve-Path $Newer).Path)`""
                $entry = @(Get-Entry)
                Assert ($entry.Count -eq 1 -and $entry[0].DisplayVersion -ne $properties.ProductVersion) 'The old version is still there.'
                Invoke-Installer @('/i', "`"$Msi`"") 1603
                $entry = @(Get-Entry)
                Assert ($entry.Count -eq 1 -and $entry[0].DisplayVersion -ne $properties.ProductVersion -and (Test-Path "$target\RemedyOs.exe")) 'The newer version was damaged.'
            }
        }
        Step 'It is removed completely, and saved originals and preferences stay' {
            Invoke-Installer '/x', "$(@(Get-Entry)[0].PSChildName)"
            Assert (-not (Test-Path $target)) 'The folder is still there.'
            Assert (-not (Test-Path $shortcut) -and -not @(Get-Entry).Count) 'The shortcut or the entry is still there.'
            $different = Compare-Object ($before -split "`n") ((Get-Untouched) -split "`n") | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" }
            Assert (-not $different) "Something else changed: $($different -join '; ')"
        }
        if ($marker) { Remove-Item 'HKLM:\SOFTWARE\RemedyOs' -Recurse }
    }
}
finally { Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue }
if ($script:failed) { "`n$script:failed steps failed."; exit 1 }
"`nAll steps passed."; exit 0
