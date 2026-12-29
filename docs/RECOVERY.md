# Undo and recover

How to get your own settings back, from the easy case to a PC that no longer starts.

## What RemedyOS keeps

| What | Where | Made |
| --- | --- | --- |
| **Saved originals** and history, machine-wide | `HKLM\SOFTWARE\RemedyOs`, only administrators can write there | By itself, before the first change of each setting |
| **Saved originals** and history, of your account | `HKCU\Software\RemedyOs` | By itself, before the first change of each setting |
| Copy of both records from before the last change | Same places, value `State.previous` | By itself |
| **Recovery files** | `Documents\RemedyOs` | When you choose Export |
| **Snapshots** | `Documents\RemedyOs\Snapshots` | When you choose Take a snapshot |
| **Notes about a running cleanup** | `%LOCALAPPDATA%\LilSmurffy\RemedyOs\cleanup-journal.json` | By itself, for each step before and after it. Gone when the cleanup is finished |
| **The driver from before** | `drivers.json` in the same folder | By itself, before Windows Update installs a graphics driver. Name, version and package, not the files |
| Your **power plan** as a file | `Documents\RemedyOs` | When you choose Save my power plan |
| **Restore point** | Windows | When you ask for it, on the page Restore & backups or in a review |

The original of a setting is saved once and never overwritten. Since version 4, each record carries a checksum, so that damage is noticed. It is on the drive before the setting changes, so a power
cut in between does not lose it. Uninstalling or deleting RemedyOS does not remove the originals.

**Good habit:** choose **History & undo > Restore & backups > Export** after bigger changes, and keep a copy on another drive.

## RemedyOS still starts

Open **History & undo**. It has two tabs: **Recent changes** and **Restore & backups**.

- **Your last change:** press Undo on Home, or in the results of a cleanup.
- **One action:** Recent changes lists every action with all its parts, and what something else changed since.
- **One thing:** press Restore next to it. Tweaks are restored on the page where you applied them, single power settings on the page Power.
- **Everything:** press Restore everything.
- **Back to a day:** choose a snapshot and press Compare with Windows. You see each difference before anything changes.
  This also takes back what Windows and other programs changed since then.
- **Removed apps:** press Install again. That works while Windows still has the files. Otherwise use the Microsoft Store.

What each way back really means, as RemedyOS names it in every review:

| Name | What it does | What it does not do |
| --- | --- | --- |
| Restore previous setting | Puts the exact state from before back, also "was not set" | Nothing is missing |
| Re-enable | Switches a part of Windows on again. Windows may ask for a restart | Settings inside that part can be the standard ones again |
| Reinstall | Installs an app again, from files that Windows still has, or from the Store | **Data that the app stored on this PC does not come back** |
| Manual recovery | You do it in Windows, and RemedyOS shows where | |
| Recovery unavailable | There is no way back. This is said before you agree | |

The same on the command line, in a PowerShell window as administrator, in the folder of RemedyOS. After using the
installer, that is `cd "$env:ProgramFiles\RemedyOs"`:

```powershell
.\remedyos-cli.exe check
.\remedyos-cli.exe list Changed
.\remedyos-cli.exe restore --kind Service --target Spooler
.\remedyos-cli.exe restore --app Microsoft.BingNews
.\remedyos-cli.exe restore --all
```

`check` looks at every saved original and says which ones could not go back, and why.

## A cleanup was interrupted

A power cut, a crash or a closed program can stop a cleanup in the middle. RemedyOS notes each step on the drive before it begins and after it ended. At the
next start, Home says "Your last changes were interrupted":

1. Press **Review unfinished changes**. RemedyOS looks at Windows again and says for each step: it is done, it is not done, or it is something else.
2. Nothing goes on by itself. Choose **Review what is left** for a new list that you approve like any other, or **Undo available changes**.
3. A step that is not listed as done has not lost its original. That was saved before the step began.

On the command line, `.\remedyos-cli.exe cleanup` says the same, and `restore --all` puts back what was changed.

## After a new driver

1. The screen may stay black for a moment while a graphics driver is installed. Wait a few minutes, and restart once.
2. On the page **Drivers**, the last run names the driver from before and the one in use now. Press **Go back to the old driver**. Windows does that, and only while it still has the old one.
3. The same by hand: **Open Device Manager** there, or run `devmgmt.msc`. Right-click the device, then **Properties > Driver > Roll Back Driver**
   ([Microsoft's description](https://support.microsoft.com/en-us/windows/experience/open-device-manager)).
4. "Windows has no driver from before", or the button is gray? Then get the version that RemedyOS names from the maker of your PC, or from the maker of the device.
5. No picture at all: start in Safe Mode as [described below](#windows-starts-but-not-properly) and go back there. Safe Mode uses the basic driver of Windows.

RemedyOS makes a restore point before it installs drivers, unless you untick that. It can bring an earlier driver back too, but Windows does not promise it.

## A new version of RemedyOS makes trouble

Open **Settings > Updates** and press **Go back**. If RemedyOS does not start at all, download the version from before from the
[list of releases](https://github.com/LilSmurffy/valorant-optimizer/releases). For the installed version, remove the newer one first in Windows Settings: Windows Installer never puts an older version
over a newer one. Saved originals and preferences stay on the PC in both cases.

## "Saved originals are damaged"

RemedyOS then changes nothing there, because it could mistake changed values for the originals. The page Restore & backups shows
**Repair**, and `.\remedyos-cli.exe repair` does the same:

1. The damaged record is kept under another name, `State.damaged-<time>`.
2. RemedyOS goes back to the copy from before the last change.
3. If that copy is damaged too, it asks before it starts an empty record. Import a recovery file afterwards.

A repair changes no setting of Windows. A record of a *newer* RemedyOS is not damaged and is never "repaired": use the
newer version.

## The record is gone

For example after cleaning tools or a new user account. If you have a recovery file:

- In the app: **Restore & backups > Recovery files > Import**
- On the command line: `.\remedyos-cli.exe import-recovery --file <file>`

Choose the `.json` file. Backups of Valorant Optimizer work too. You see the list first. Importing changes no setting: it
gives RemedyOS its memory back, and then you can restore. It never replaces an original that RemedyOS still has.

Only use files that you saved yourself. RemedyOS treats each file as untrusted: it takes only settings that it can change
itself, never protected ones, and says how many it left out.

## Without RemedyOS

An export writes up to three files. The two `.reg` files work on any Windows:

1. Open `RemedyOs-recovery-<time>-user.reg` in Notepad and read it. Then double-click it.
2. Do the same with `RemedyOs-recovery-<time>-machine.reg`. It needs administrator rights.
3. Services, tasks, Windows features, DNS and the page file cannot be written safely as registry values. The files list
   them as comments, with the command or the place to click, for example `sc.exe config 'Spooler' start= auto`. Run the
   commands in PowerShell as administrator.
4. Restart Windows.

Your power plan: `powercfg /import <full path of the .pow file>`, then choose it in the Control Panel under Power Options.
RemedyOS never edits your own plan. It works on a copy, so choosing your own plan again is enough.

## Windows starts, but not properly

1. Start in **Safe Mode**: hold Shift while you choose Restart, then Troubleshoot > Advanced options > Startup Settings >
   Restart, then 4.
2. Start `remedyos-cli.exe restore --all`. It has no window of its own and needs little of Windows. If it does not
   start either, use the `.reg` files.

## Windows does not start

1. Switch the PC off during startup three times in a row. Windows then opens its recovery environment.
2. Choose Troubleshoot > Advanced options > **System Restore** and a point from before the change. This is why RemedyOS
   offers a restore point for risky changes.

System Restore takes back services, tasks and registry values, also those RemedyOS did not change. It leaves your files
alone.

## What cannot be undone

- Deleted temporary files, and an emptied Recycle Bin
- Data of a removed app, and removed apps that Windows no longer has files for
- The snapshots of Recall, if you switch Recall off for good

RemedyOS says so before it does one of these.

## What was tried

On a real Windows, on virtual PCs that were thrown away afterwards: restoring one tweak, restoring all of them, and restoring after RemedyOS was
ended in the middle of a change. Every value was compared with before. Restoring what an older version of RemedyOS or Valorant Optimizer
had changed worked as well, after an update.

Repairing a damaged record, importing a recovery file and going back to a snapshot were tried with automatic tests in memory only. Importing a power
plan, Safe Mode and System Restore were **not** tried. See the [test results](TEST-RESULTS.md).
