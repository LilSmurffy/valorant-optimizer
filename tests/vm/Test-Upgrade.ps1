<#
.SYNOPSIS
  Updates a real installation of an older version, with a setting changed by that version, and checks that the original still comes back.
  Then RemedyOS updates itself: to a new version, to one that does not start, and back to an older one.
.DESCRIPTION
  Downloads the older versions from the releases of the project and compares their checksums. Only on the throwaway PCs of GitHub.
.PARAMETER Msi
  The new installer.
.PARAMETER Older
  Tags of older releases with an installer.
#>
param([Parameter(Mandatory)][string]$Msi, [string[]]$Older = @('v3.0.0-alpha.1', 'v4.0.0-alpha.1', 'v4.0.0', 'v4.1.0-alpha.1', 'v4.1.0-alpha.2'), [string]$Legacy = 'v2.1.0', [string]$Repository = 'LilSmurffy/valorant-optimizer')
. (Join-Path $PSScriptRoot 'VmKit.ps1')
$Msi = (Resolve-Path $Msi).Path
$target = Join-Path $env:ProgramFiles 'RemedyOs'; $cli = Join-Path $target 'remedyos-cli.exe'
$user = Join-Path $env:LOCALAPPDATA 'LilSmurffy\RemedyOs'
# One value of the PC and one of the user, with originals that no program would choose by itself
$machine = @{ Path = 'HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl'; Name = 'Win32PrioritySeparation'; Id = 'game-first'; Original = 24 }
$own = @{ Path = 'HKCU\Software\Microsoft\GameBar'; Name = 'AutoGameModeEnabled'; Id = 'game-mode'; Original = 0 }
function Set-Originals { foreach ($v in $machine, $own) { $key = "Registry::$($v.Path -replace '^HKLM', 'HKEY_LOCAL_MACHINE' -replace '^HKCU', 'HKEY_CURRENT_USER')"; if (-not (Test-Path $key)) { [void](New-Item $key -Force) }; Set-ItemProperty $key $v.Name $v.Original -Type DWord } }
function Assert-Originals { foreach ($v in $machine, $own) { $is = Read-Value $v.Path $v.Name; Assert ($is -eq "DWord: $($v.Original)") "$($v.Name) is '$is' instead of $($v.Original)." } }
function Assert-Changed { foreach ($v in $machine, $own) { $is = Read-Value $v.Path $v.Name; Assert ($is -ne "DWord: $($v.Original)") "$($v.Name) was not changed." } }
function Clear-Records { foreach ($k in 'HKLM:\SOFTWARE\RemedyOs', 'HKCU:\Software\RemedyOs', 'HKLM:\SOFTWARE\ValorantOptimizer') { if (Test-Path $k) { Remove-Item $k -Recurse } }; if (Test-Path $user) { Remove-Item $user -Recurse } }

foreach ($tag in $Older) {
    $folder = Join-Path $env:RUNNER_TEMP $tag
    Step "${tag}: download, checksum and installation" {
        Assert (-not (Get-InstalledEntry)) 'Something is installed already.'; Clear-Records; Set-Originals
        gh release download $tag --repo $Repository --dir $folder --pattern '*-win-x64-setup.msi' --pattern 'SHA256SUMS.txt'; Assert ($LASTEXITCODE -eq 0) 'The download failed.'
        $file = Get-Item "$folder\*.msi"; $line = Get-Content "$folder\SHA256SUMS.txt" | Where-Object { $_ -like "*$($file.Name)" }
        Assert ((Get-FileHash $file).Hash -eq $line.Split(' ')[0]) 'The checksum is wrong.'
        Invoke-Msi '/i', "`"$($file.FullName)`""; Assert (@(Get-InstalledEntry).Count -eq 1) 'It is not installed.'
    }
    Step "${tag}: the older version changes two settings, and has preferences" {
        & $cli apply --id "$($machine.Id),$($own.Id)" --yes | Out-Null; Assert-Changed
        [void](New-Item -ItemType Directory -Force $user); '{ "Theme": "Light", "RefreshSeconds": 7 }' | Set-Content (Join-Path $user 'settings.json') -Encoding ascii
    }
    Step "${tag}: the new version replaces it" {
        Invoke-Msi '/i', "`"$Msi`""; $entry = @(Get-InstalledEntry); Assert ($entry.Count -eq 1) "There are $($entry.Count) entries."
        $link = @(Get-ChildItem ([Environment]::GetFolderPath('CommonPrograms')) -Filter 'RemedyOS.lnk').Name; Assert ($link -ceq 'RemedyOS.lnk') "The Start menu has '$link'."
        $version = (Get-Item (Join-Path $target 'RemedyOs.exe')).VersionInfo.ProductVersion; $should = (Split-Path $Msi -Leaf) -replace '^RemedyOs-|-win-.*$'; Assert ($version -eq $should) "The files say $version instead of $should."
        "        now $version"; Assert-Changed
    }
    Step "${tag}: the new version knows the changes, the originals and the preferences" {
        $status = @((Invoke-Cli $cli @('status')).Tweaks | Where-Object { $_.Id -in $machine.Id, $own.Id }); Assert (($status.Condition | Select-Object -Unique) -eq 'Applied') "It says: $(($status | ForEach-Object { "$($_.Id) $($_.Condition)" }) -join ', ')"
        foreach ($v in $machine, $own) { $saved = ($status | Where-Object Id -EQ $v.Id).Settings[0].Original; Assert ($saved -eq "$($v.Original)") "The original of $($v.Id) is '$saved'." }
        Assert ((Get-Content (Join-Path $user 'settings.json') -Raw) -match '"RefreshSeconds": 7') 'The preferences are gone.'
        [void](Invoke-Cli $cli @('check')); Assert ($script:Code -eq 0) 'The check of the backups found something.'
    }
    Step "${tag}: removing the new version keeps the originals, and after installing it again everything goes back" {
        $product = @(Get-InstalledEntry)[0].PSChildName; Invoke-Msi '/x', $product; Assert (-not (Test-Path $target)) 'The folder is still there.'; Assert-Changed
        Assert ((Read-Value 'HKLM\SOFTWARE\RemedyOs' 'State') -ne 'not set' -and (Read-Value 'HKCU\Software\RemedyOs' 'State') -ne 'not set') 'The saved originals are gone.'
        Invoke-Msi '/i', "`"$Msi`""; [void](Invoke-Cli $cli @('restore', '--all', '--yes')); Assert-Originals
        Invoke-Msi '/x', @(Get-InstalledEntry)[0].PSChildName
    }
}

# Updates that RemedyOS installs by itself: the helper of the installed version gets the file, as from the button in Settings
if ($Older) {
    # The same installer as another product, so that Windows sees a new version. The broken one lacks a file that the programs need
    function New-Variant([string]$Name, [switch]$Broken, [guid]$Code = [guid]::NewGuid()) {
        $file = Join-Path $env:RUNNER_TEMP $Name; Copy-Item $Msi $file; & (Join-Path $PSScriptRoot 'Edit-Msi.ps1') -Msi $file -Broken:$Broken -Code $Code; $file
    }
    function Invoke-Update([string]$File, [string[]]$More = @()) {
        if (Test-Path 'HKLM:\SOFTWARE\RemedyOs') { Remove-ItemProperty 'HKLM:\SOFTWARE\RemedyOs' Update -ErrorAction SilentlyContinue }
        & $cli worker update --file $File --sha256 (Get-FileHash $File).Hash @More; Assert ($LASTEXITCODE -eq 0) "The helper ended with $LASTEXITCODE."
        for ($i = 0; $i -lt 240 -and ($said = Read-Value 'HKLM\SOFTWARE\RemedyOs' 'Update') -eq 'not set'; $i++) { Start-Sleep 1 }
        Assert ($said -ne 'not set') 'The update did not come to its end.'
        # It opens the window again. Nobody needs it here, and it would hold the files
        for ($i = 0; $i -lt 30 -and -not (Get-Process RemedyOs -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }; Assert ($i -lt 30) 'RemedyOS was not opened again.'
        Get-Process RemedyOs | Stop-Process -Force -PassThru | Wait-Process; "$said".Substring(8) | ConvertFrom-Json
    }
    function Get-Now { $entry = @(Get-InstalledEntry); Assert ($entry.Count -eq 1) "There are $($entry.Count) entries."; [pscustomobject]@{ Product = $entry[0].PSChildName; Version = (Get-Item (Join-Path $target 'RemedyOs.exe')).VersionInfo.ProductVersion } }

    Step 'Update by RemedyOS: a new version is installed' {
        Clear-Records; Set-Originals; Invoke-Msi '/i', "`"$Msi`""; & $cli apply --id "$($machine.Id),$($own.Id)" --yes | Out-Null; Assert-Changed
        $before = Get-Now; $result = Invoke-Update (New-Variant 'new.msi'); $now = Get-Now
        Assert ($result.Outcome -eq 0) "It says: $($result.Outcome) $($result.Text)"; Assert ($now.Product -ne $before.Product) 'It is still the product from before.'
    }
    Step 'Update by RemedyOS: a version that does not start is replaced by the one from before' {
        $before = Get-Now; $result = Invoke-Update (New-Variant 'broken.msi' -Broken); $now = Get-Now
        Assert ($result.Outcome -eq 2 -and $result.Text -match 'did not start.*put back') "It says: $($result.Outcome) $($result.Text)"
        Assert ($now.Product -eq $before.Product) 'It is not the product from before.'; & $cli --version | Out-Null; Assert ($LASTEXITCODE -eq 0) 'The version from before does not start.'
    }
    Step 'Update by RemedyOS: a file that was changed after the approval is refused' {
        $before = Get-Now; $ErrorActionPreference = 'Continue'; & $cli worker update --file $Msi --sha256 ('0' * 64) 2>&1 | Out-Null; $code = $LASTEXITCODE; $ErrorActionPreference = 'Stop'
        Assert ($code -ne 0) 'It was accepted.'; Assert ((Get-Now).Product -eq $before.Product) 'Something was installed.'
    }
    Step 'Update by RemedyOS: nothing is installed when another program registered the new or the installed version for this account alone' {
        $before = Get-Now; $new = [guid]::NewGuid(); $file = New-Variant 'twice.msi' -Code $new
        foreach ($code in $new, [guid]$before.Product) {
            # Windows writes the code of a product in another order there: the first three groups backwards, and then each pair
            $n = $code.ToString('N').ToUpper(); $key = 'HKCU:\Software\Microsoft\Installer\Products\' + -join ((7..0) + (11..8) + (15..12) + (16..31 | ForEach-Object { $_ -bxor 1 }) | ForEach-Object { $n[$_] })
            [void](New-Item $key -Force); Set-ItemProperty $key ProductName 'Somebody else'; try { $result = Invoke-Update $file } finally { Remove-Item $key -Recurse }
            Assert ($result.Outcome -eq 2 -and $result.Text -match 'your account alone') "It says: $($result.Outcome) $($result.Text)"; Assert ((Get-Now).Product -eq $before.Product) 'Something was installed.'
        }
    }
    Step "Update by RemedyOS: it goes back to $($Older[-1]), and the originals stay" {
        $old = (Get-Item (Join-Path $env:RUNNER_TEMP "$($Older[-1])\*.msi")).FullName; $result = Invoke-Update $old @('--back')
        Assert ($result.Outcome -eq 0) "It says: $($result.Outcome) $($result.Text)"; $is = (Get-Now).Version; Assert ("v$is" -eq $Older[-1]) "It is $is."
        Assert-Changed; [void](Invoke-Cli $cli @('restore', '--all', '--yes')); Assert-Originals
    }
    Step 'Update by RemedyOS: nothing is left of the folders for it, and one that somebody else made in Windows\Temp stays' {
        Invoke-Msi '/i', "`"$Msi`""; $foreign = New-Item -ItemType Directory (Join-Path $env:windir "Temp\RemedyOs-update-$([guid]::NewGuid().ToString('N'))"); & $cli worker update-tidy
        $left = @(Get-ChildItem $env:ProgramFiles, (Join-Path $env:windir 'Temp') -Filter 'RemedyOs-update-*'); Remove-Item $foreign.FullName -ErrorAction SilentlyContinue; Assert ("$($left.Name)" -eq $foreign.Name) "Left: $($left.Name -join ', '), and somebody else's is $($foreign.Name)."
        Invoke-Msi '/x', @(Get-InstalledEntry)[0].PSChildName
    }
}

if ($Legacy) {
    Step "${Legacy} (Valorant Optimizer): it changes settings, and RemedyOS takes over the values from before it" {
        Clear-Records; Set-Originals; $plan = Get-ActivePlan
        $folder = Join-Path $env:RUNNER_TEMP $Legacy; gh release download $Legacy --repo $Repository --dir $folder --pattern '*.zip'; Assert ($LASTEXITCODE -eq 0) 'The download failed.'
        Expand-Archive (Get-Item "$folder\*.zip").FullName "$folder\app"; $old = (Get-ChildItem "$folder\app" -Recurse -Filter 'Valorant-Optimizer.ps1')[0].FullName
        $said = powershell.exe -NoProfile -ExecutionPolicy Bypass -File $old -Action Apply -Only 'game-first,game-mode,pcie-full-speed' -Yes 2>&1; $changed = Read-Value $machine.Path $machine.Name
        Assert ($changed -ne "DWord: $($machine.Original)") "The old program changed nothing: $(($said | Select-Object -Last 4) -join ' ')"
        Invoke-Msi '/i', "`"$Msi`""
        # Before the first change of its own for the whole PC, so that the record of originals never starts with values of the old program
        & $cli import-legacy --yes | ForEach-Object { "        $_" }; Assert ($LASTEXITCODE -eq 0) 'The import failed.'
        [void](Invoke-Cli $cli @('restore', '--all', '--yes')); Assert-Originals
        Assert ((Get-ActivePlan) -eq $plan) "The power plan from before is not active: $(Get-ActivePlan) instead of $plan."
        Invoke-Msi '/x', @(Get-InstalledEntry)[0].PSChildName
    }
    Step "${Legacy} (Valorant Optimizer): without an import, the first change of RemedyOS still saves the values from before it" {
        Clear-Records; Set-Originals; $old = (Get-ChildItem (Join-Path $env:RUNNER_TEMP "$Legacy\app") -Recurse -Filter 'Valorant-Optimizer.ps1')[0].FullName
        [void](powershell.exe -NoProfile -ExecutionPolicy Bypass -File $old -Action Apply -Only 'game-first,game-mode' -Yes 2>&1)
        # Something sets the values again afterwards, so that RemedyOS has something to change. These values are nobody's originals
        Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl' Win32PrioritySeparation 40; Set-ItemProperty 'HKCU:\Software\Microsoft\GameBar' AutoGameModeEnabled 0
        Invoke-Msi '/i', "`"$Msi`""; & $cli apply --id "$($machine.Id),$($own.Id)" --yes | ForEach-Object { "        $_" }
        [void](Invoke-Cli $cli @('restore', '--all', '--yes')); Assert-Originals; Invoke-Msi '/x', @(Get-InstalledEntry)[0].PSChildName
    }
}
Complete-Test
