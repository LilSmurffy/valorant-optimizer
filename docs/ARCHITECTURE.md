# Architecture

How RemedyOS is built, and why. How to build it yourself is in [BUILDING.md](BUILDING.md).

## The parts

```text
RemedyOs.UI  ─┐                          the app, always without administrator rights
RemedyOs.CLI ─┤                          command line, and the helper with administrator rights
              ├─ RemedyOs.Diagnostics    health, recommendations, Bad Tweak Detector, snapshots, crashes
              ├─ RemedyOs.Optimization   the tweak catalog, the engine, profiles, game sessions, cleanup, drivers
              ├─ RemedyOs.Management     services, tasks, startup, apps, features, network, storage, downloads, updates of RemedyOS
              ├─ RemedyOs.Packages       App Center: the list of apps, Windows Package Manager, the queue, installer files
              ├─ RemedyOs.Benchmark      synthetic tests, frame times, comparisons
              ├─ RemedyOs.Gaming         finding games
              ├─ RemedyOs.Hardware       detection and live readings
              ├─ RemedyOs.Recovery       saved originals, history, import and export
              ├─ RemedyOs.Security       protected areas, trust in the helper, signatures of files
              └─ RemedyOs.Core           registry, power plans, preferences, log
```

A project only uses projects further down. The app and the command line use the same engine, so both follow the same rules.

## What happens when you change something

1. **Look.** Every value is read from Windows now. Nothing is remembered from last time.
2. **Fit.** Rules check the hardware, the Windows build and the edition. A tweak that does not fit says why.
3. **Review.** A dialog lists each value before and after, disadvantages, what cannot be undone, and changes of other
   programs that would be overwritten. Nothing happened until here.
4. **Save.** The original goes to the drive and is read back. If that fails, nothing is changed. An original that is
   already there is never replaced. "Did not exist", "was empty" and "had a value" are three different things.
5. **Change.** Only the listed values are written.
6. **Check.** Each value is read back. What Windows did not accept is reported as failed, and the values of that tweak
   are put back.

Doing the same again changes nothing. A dry run (`plan`) does steps 1 to 3.

## Cleanup

The page *Clean up Windows* is no second engine. It makes one list, and hands each line to the part that already knows how to change and restore it: tweaks to the tweak engine,
services, tasks, startup entries and features to the item engine, apps to the app list. Saved originals stay in the one record there is.

```text
scan  →  inventory  ─┐
rules (cleanup.json) ─┼─  planner  →  plan  →  review  →  approval  →  batch  →  read back  →  results
choices of the user  ─┘   pure logic                      SHA-256       journal
```

- **Inventory:** what Windows has now. Reading it changes nothing. What could not be read is named, and a list with gaps is never called complete.
- **Rules:** 86 of them, each with its target, the releases it was written for, what stops, what is lost, the way back, what needs it, and a source. Ids and types only,
  never a command. The same rules are used by the window, the command line, imported presets and the telemetry page.
- **Planner:** a function without side effects. When reasons contradict each other, this order counts: protected or decided by a company, needed by something that is kept, always
  keep, the choice of the user, the preset. Everything unknown is kept.
- **Approval** is the SHA-256 of the exact list: account, Windows build, rules, every target with its state from before and after. RemedyOS scans once more right before
  the start. If anything is different, the code no longer fits, nothing is done, and the new list is shown.
- **Batch:** changes that can go back come first, uninstalls last. Each step is checked again right before it: if the state is no longer the one that was shown, the step is
  skipped. Machine-wide steps go to the helper in one request, so there is one question of Windows at most. Apps are only removed for the signed-in account.
- **Journal:** `cleanup-journal.json` notes each step before it begins and after it ended. If it is cut off, the next start looks at Windows and says what became of each
  step. Nothing is repeated by itself. The journal is no second backup: originals are saved where they always were, before each step.
- **Presets and files** hold ids and choices. Opening one, scanning, a scheduled scan or an update of RemedyOS never applies anything, and there is no code path from
  there to the batch without the approval.

## Drivers

Installing drivers is a transaction of its own. No tweak, profile, preset or cleanup rule can contain one, and a unit test makes sure of it.

1. **Identity.** Devices are recognized by the hardware IDs of Windows, not by their name. Virtual, basic and unknown ones are only shown.
2. **Search.** Windows Update is asked through its documented interface (Windows Update Agent). For a GeForce card, NVIDIA's lookup service is asked, the one behind its download page.
   For Intel, its public driver list is loaded and searched on the PC. Neither answer is trusted further than its address on a server of that company.
3. **Judge.** One function decides for the window and for the helper: does the offer name exactly this device, for a laptop also this model, is it from the same maker and newer, is it
   alone and without questions? Otherwise RemedyOS says why not.
4. **Load.** Packages are loaded without administrator rights and only kept if the signature is valid and names NVIDIA Corporation or Intel Corporation.
5. **Approval** is one list: each driver with its devices, the version of now, and the SHA-256 of a package.
6. **The helper** gets only that list. It makes the restore point, judges again, copies a package into a folder that only administrators can open, checks SHA-256 and signature of the copy, and
   starts it with options from a fixed list. It takes no address and no option from outside.
7. **Second look.** Only what the device reports afterwards counts as the result, also after a restart: verified, waiting for a restart, unchanged, different, or a problem.

| Package | Options | Described by |
| --- | --- | --- |
| NVIDIA | `-s -n Display.Driver`, and `HDAudio.Driver`, `Display.PhysX` if wanted. For everything `-s -n` | [NVIDIA's guide for Windows](https://docs.nvidia.com/datacenter/tesla/driver-installation-guide/windows.html) |
| Intel graphics | `-s --noExtras`. For everything `-s` | The readme of the package |
| Intel Wi-Fi | `-q -s`, and `-norestart`, which every installer made with WiX has | [Intel](https://www.intel.com/content/www/us/en/support/articles/000055825/wireless.html) |

It waits while a game runs, on battery, on a metered connection, while Windows Update is busy, and when a restart is pending. **Going back** uses
[`DiRollbackDriver`](https://learn.microsoft.com/windows/win32/api/newdev/nf-newdev-dirollbackdriver), the function behind the button of Device Manager. Windows keeps one driver
from before for each device, so there is one step back and not more.

**What was left out:** unpacking a package and taking parts away, as NVCleanstall does. That breaks the signature of the package, and NVIDIA does not describe it. AMD's package, because AMD
describes no way to choose parts without a window. Intel's cards of their own, because that installer can also change the firmware of a card.

## Updates of RemedyOS

A program cannot exchange its own files while it runs, so a copy of the helper does it after the window was closed.

| | Installed | Portable |
| --- | --- | --- |
| Loaded and compared with the SHA-256 that GitHub names | Without administrator rights | The same |
| Who exchanges | The helper with administrator rights copies the installer and itself into a folder that only administrators can open, checks the SHA-256 there, and starts the copy | A copy of the helper in the folder with the preferences, without administrator rights |
| How | Windows Installer, which puts everything back when it fails | The new files are unpacked next to the old ones and then only renamed. Files that are not from RemedyOS stay |
| Way back | The installer that Windows keeps of the old version | The old files, until the new version has started once |
| Did it work? | The new version has to start and say its number. Otherwise the old one comes back | The same |

The result is written down by the copy and told by the next start. The installed version keeps it in `HKLM\SOFTWARE\RemedyOs`, where only administrators can write.

## Administrator rights

The app never runs with administrator rights. For a machine-wide change it starts `remedyos-cli.exe` through the Windows
prompt, for this one job.

| Danger | What stands against it |
| --- | --- |
| Somebody hands the helper a command | It takes no commands. It takes tweak ids, which it looks up in its own built-in catalog, or a file with single changes |
| The file is swapped after you approved it | The helper gets the SHA-256 of the file you approved, and refuses any other. For a download it is the one of what the server sent, not of what lies on the disk later |
| Something of another program is taken for a part of RemedyOS | The folder of an update lies in `Program Files`, where only administrators can create something, so what is deleted there later is its own. The way back only uses an installer that Windows keeps for the whole PC, not one that somebody registered for their own account |
| A tweak, profile, recovery file or registry edit touches security | The engine refuses protected areas itself: Defender, firewall, updates, Secure Boot, TPM, Memory Integrity, User Account Control, driver signatures, anti-cheat, Safe Mode, SmartScreen, and keys that can stop or replace programs |
| A game or its anti-cheat sees RemedyOS as an attack | Other programs are asked only for their name, file, times and size, with a right that gives no access to their memory. Nothing is injected. The one thing that can be set is the efficiency mode of background programs you choose |
| A library is put next to an installer that runs with administrator rights | Driver packages and updates run from a folder that only administrators can open |
| Another person on this PC swaps the helper | Its folder and file are checked right before. If other accounts can write there, it does not start |
| Files are swapped between the check and the start | They are held open until the helper is done |
| .NET is told to load foreign code into the helper | The known variables for that are looked for, and the helper does not start |
| A foreign library next to the program | Windows' own libraries are only loaded from `System32` |
| The record of your account is edited to change the whole PC | Entries in it can only lead to settings of the account |

**What remains.** The portable version lies in a folder that you can change, and so can every program you start. Such a
program could replace RemedyOS as a whole and wait until you say "Yes" to Windows. No check inside a program can prevent
that. Use the installer if you want to close this gap: only administrators can write to `Program Files`.

Windows Installer also looks at what is registered for your account alone, and every program you start can change that.
Before RemedyOS installs or removes one of its versions it asks whether there is such an entry, and then stops. An entry
that is made in the moment after the question would not be noticed.

RemedyOS does not use TrustedInstaller, does not take ownership of anything, and does not change permissions.

## Where things are kept

| What | Where |
| --- | --- |
| Saved originals and history | `HKLM\SOFTWARE\RemedyOs` and `HKCU\Software\RemedyOs`, with a checksum and a copy from before the last change |
| Preferences, own profiles, measurements, log | `%LOCALAPPDATA%\LilSmurffy\RemedyOs` |
| Choices and presets of the cleanup, the journal, which driver was there | The same folder: `cleanup.json`, `cleanup-presets.json`, `cleanup-journal.json`, `drivers.json` |
| Loaded versions of RemedyOS, and how the last update went | The same folder: `Update`, `update.json`, `update-result.json` |
| Exports, snapshots, reports | `Documents\RemedyOs` |

There is no service, no driver, no startup entry, no account and no tracking. When RemedyOS goes online is listed in the
[user guide](GUIDE.md#what-goes-online).

## App Center

`src/RemedyOs.Packages/apps.json` holds what RemedyOS picked: ids of packages, publishers, short descriptions, aliases and processors. It holds no
download address and no option for an installer. Everything else comes from Windows Package Manager at the moment you look.

| Question | Answer |
| --- | --- |
| How does RemedyOS talk to Windows Package Manager? | Through its documented interface (`Microsoft.Management.Deployment`), not by reading the text of `winget`. So it works in every language of Windows |
| Can a list from outside run something? | No. It holds ids and sources only, is checked, shown, and only ticked. Ids with spaces, options or paths are refused |
| Who gets administrator rights? | The installer of the app, through Windows' own prompt. Only the engine of RemedyOS can start its helper with administrator rights, and the engine does not know the App Center at all. A unit test makes sure that it stays that way |
| How does an installer file run without its window? | Windows Installer with `/qn /norestart`, MSIX through the interface of Windows, and EXE files with the options that [Inno Setup](https://jrsoftware.org/ishelp/index.php?topic=setupcmdline), [NSIS](https://nsis.sourceforge.io/Docs/Chapter3.html) and [WiX](https://docs.firegiant.com/wix/) describe. The kind is read from the file. Anything else is left out. The file is held open from the check of its SHA-256 to the end |
| Can the check of a file be skipped? | No. The option for it is never set, and nothing in the app offers it |
| How is a success checked? | RemedyOS asks again what is installed, for up to 30 seconds, because some installers go on in the background. For classic programs it also looks into Windows itself, because Windows Package Manager can miss a removal |
| What if it hangs? | A job without any sign of life for 30 minutes is given up, and the ones after it are not started, because the installer may still be at work |

`remedyos-cli apps validate` compares every entry with the source. GitHub does that every week, on x64 and ARM64.

## The interface

WinUI 3 stayed, because it already gave everything that version 4 needed: the materials of Windows 11, high-DPI, keyboard
and screen readers, without a browser inside the program.

- **The way through it.** `PageMap.cs` is the one list of all pages: id, title, title in 4.0, place and words to find it. The menu, the tabs, Ctrl+K, the page Help and
  [the table of old and new places](MIGRATION.md#where-the-pages-are-now) follow it, and unit tests compare them. The ids never change, because settings files hold them.
- **Guided and advanced** are two views of the same page and the same plan, not two pages.
- **The logo** is drawn by the app: an own mark, a peak with a pulse at its foot. Its movement stops with the animations of Windows.
- **Colors** are in one dictionary with a dark, a light and a high-contrast set. Seven accent colors, or the one of Windows,
  were chosen so that text on them stays readable. Unit tests compute the contrast.
- **Shape.** The page is a sheet that floats next to the menu, as in KDE Plasma, with lists in round boxes, as in GNOME. No code, icon or picture is from there.
- **The font** is CMU Typewriter Text, in one file next to the program. `App.xaml` names it once for each theme, followed by fonts of Windows for characters it does not have and for a PC
  where the file is gone. WinUI's own text styles name another font, so they are made again there. It has one weight, and Windows draws the bold from it.
- **Movement** is made of springs that the graphics chip calculates (`Look.cs`): nothing runs on the processor meanwhile, and nothing at all once they rest. One watcher for each window looks for
  what is under the pointer, so no button has handlers of its own. Off when Windows' animation effects are off, or by a switch in the settings.
- **Sounds** are calculated from sine waves when they are first needed (`Tones.cs`), so there are no recordings. Windows plays them from memory, as a part of the system sounds.
- **Reading Windows** happens beside the interface. Lists only build the rows that are visible.
- **Memory.** The manifest of the window asks for the segment heap, because the old memory manager kept much free memory in scattered pieces. The helper and the command line tool end
  after their work and do not need it. [Measured](BENCHMARKS.md#remedyos-itself)
- **Live readings** run only while a page shows them, and pause while the window is minimized.
- **Charts** are drawn by RemedyOS itself, with a value under the pointer, arrow keys, and the same numbers as text.

## Tweaks

`src/RemedyOs.Optimization/catalog.json` holds every tweak: id, plain and technical text, disadvantages, risk, evidence, sources,
hardware and Windows rules, conflicts, and the values. The ids never change, because saved originals refer to them. A unit
test makes sure that each entry is complete and that [TWEAKS.md](TWEAKS.md), which is made from it, is up to date.

What was looked at and left out is in [TWEAK-CATALOG.md](TWEAK-CATALOG.md), and what was learned from other projects in
[REFERENCE-AUDIT.md](REFERENCE-AUDIT.md).

## Sandbox

With `--sandbox`, the registry, power plans and everything that changes Windows are replaced by copies in memory. The rest of
the program is the same. Most tests run this way, and it is why RemedyOS can be tried without any risk.
