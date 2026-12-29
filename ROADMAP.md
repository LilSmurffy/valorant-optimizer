# Roadmap

What RemedyOS can do, what is missing, and what comes next. Update this file with every change, so work can continue from here.

`[x]` works and was tested · `[~]` partly · `[ ]` not built. The app has no buttons for things that are not built.

Last updated: 30 December 2026, after the preview 4.1.0-alpha.2 was published. The newest final version is 4.0.0. Every release needs the owner's approval.

## Next, in this order

1. **Code signing.** Without it, Windows does not let RemedyOS start where Smart App Control is on, and SmartScreen warns. Needs a certificate in
   the owner's name. The release workflow is ready for it: [how to switch it on](docs/BUILDING.md#switching-signing-on)
2. Three people who never saw the app: [the script](docs/USABILITY-TEST.md) is ready, and nobody has done it yet
3. The cleanup on real Windows 10 22H2 and Windows 11 22H2, 23H2, 24H2 and 26H2: [the list to go through](docs/WINDOWS-COMPATIBILITY.md#try-it-on-another-windows)
4. One real driver through the page Drivers, and back again, on a spare PC: NVIDIA, AMD and Intel graphics, and Intel Wi-Fi
5. Measure a real game, and compare with another tool
6. Other hardware: AMD, Intel Arc, desktop PCs, Windows 10, a physical ARM64 PC
7. Try the remaining changes for real, on a throwaway PC: corrections of the detector, boot options, making and deleting power plans,
   Windows features

## Modules

**The way through the app**
- [x] Six places, tabs, Advanced tools, Ctrl+K with the old names, Back, one page Help. [Where every page of 4.0 is now](docs/MIGRATION.md#where-the-pages-are-now)
- [x] Guided and advanced view of the same pages and the same plan
- [x] 100, 125, 150 and 175 % scale, 150 % text, high contrast, light and dark, without animations, and with the keyboard only
- [~] Easy for beginners: built for it, and not watched with real people yet

**Home**
- [x] One next step: scan, review, go on, or see what was interrupted. PC details with live readings
- [x] PC health: protection, updates, drives, devices, crashes. No score
- [x] Recommendations with their reason. Can be hidden and shown again
- [~] Temperatures: graphics card yes, processor no (see Limits)

**Clean up Windows, Telemetry**
- [x] 86 rules for apps, startup, services, tasks, features and settings, each with what stops, what is lost and the way back
- [x] Seven goals and own presets, 14 things to keep, search, filters, undo and redo of choices, HTML, text and JSON
- [x] Approval of exactly one list, a result for each step, undo of the whole, and a journal for a cut-off cleanup
- [~] Six releases of Windows have rules. [Which of them were really tried](docs/WINDOWS-COMPATIBILITY.md)
- [ ] Removing apps for other accounts or for new accounts. They are shown only

**Drivers**
- [x] Every device with its driver, one list to approve, minimal, driver only or everything, optional parts, and five goals
- [~] Loading and installing from Windows Update, NVIDIA and Intel, and going back: the search and the signatures were tried with the real servers, the installation with invented devices only
- [ ] AMD's own package. AMD describes no way to install it without a window and with a choice of parts, so AMD comes through Windows Update

**Updates of RemedyOS**
- [x] Looks, loads, checks, shows what is new, installs, and puts the old version back when the new one does not start

**App Center**
- [x] 289 apps in 19 categories, compared with Windows Package Manager on x64 and ARM64 before each release and every week
- [x] Install, update and remove several, with a review, a result for each, and Try again. Search in the whole source, the Microsoft Store after a yes
- [x] Installer files of your own, several at once and without their windows: MSI, MSIX, and EXE made with Inno Setup, NSIS or WiX
- [x] Collections, lists to take along, extensions for browsers, links for what the source does not have
- [~] On a new Windows account, the first app that another program installs only for you can take two minutes to show up

**Sound, Devices, Firmware & Security, Windows Tools**
- [x] Volume and formats, processor cores, interrupts, USB, Bluetooth, BIOS, protections. Reading only, except for volume and mute
- [x] DISM and SFC with real progress and result, 30 tools of Windows

**Everyday settings, Tweak Explorer, Profile Manager**
- [x] 73 tweaks with benefit, disadvantages, risk, evidence, source, conflicts, and where they were tried
- [x] Balanced, Gaming, Competitive, Performance, Battery Saver, Privacy, Minimal, and own profiles: make, copy, edit, compare, import, export
- [x] Review before every change, restore point on request, read-back afterwards, single restore
- [x] Leaves settings alone that a policy or a company decides about
- [x] Notices what something else changed later, and says so before overwriting it

**Games**
- [x] Steam, Epic Games, Riot, Battle.net, EA app, Ubisoft Connect, Xbox app, Minecraft, Roblox, and games added by hand
- [~] For some Steam games the program stays unknown. Choose it once by hand
- [x] Sessions with settings, a power plan and slowed-down background programs of your choice. They go back when the game ends, also
  after a crash or power cut
- [x] Covers, Play through the launcher, comparison of two recordings, statistics over time
- [~] Frame times, percentiles, hitches, use of processor, graphics and memory, with a history. Right within 1 % for a test program with a
  known pace. Not tried with a real game, DirectX 9, DirectX 12 or Vulkan
- [x] Real Valorant FPS from the game's own logs

**Power**
- [x] Every plan and setting, explained, with charger and battery values. Compare, copy, edit, put single settings back
- [x] Plans as files. [ ] Creating, changing and deleting a real plan was not tried for real

**CPU & memory, Displays & tuning, Network, Storage**
- [x] What is really set, what uses the most, page file, screens and refresh rates, shader caches, undervolting guide
- [x] Adapters, delay, jitter, lost packets, comparison of DNS servers, connection history, what TCP is set to. No TCP tweaks
- [x] Drives, health, TRIM, large files, temporary files after a preview. Nothing is ticked beforehand

**Installed apps, Services, Startup apps, Scheduled tasks, Windows features**
- [x] Kinds, sizes, publisher, risk, dependencies, missing programs, what each startup program used
- [x] Protects core, security, sign-in, network, sound, input, recovery, update and anti-cheat parts
- [~] Classic programs are listed only. Their own uninstaller starts from Windows Settings

**Privacy, Windows AI, Personalization**
- [x] 26 privacy, 6 AI and 12 look and taskbar tweaks, all with documentation. App permissions with links into Windows Settings
- [x] Says when a PC or an edition of Windows does not have a function

**Bad Tweak Detector**
- [x] 33 checks in ten areas. Only looks, until corrections are allowed. A correction goes through the saved originals
- [x] Leaves policies of companies alone and calls unusual values unusual, not wrong

**Benchmarks, System diagnostics**
- [x] Eight tests, snapshots with rounds, median, spread, warnings, charts, JSON and CSV
- [x] Crashes, slow starts, crash files, programs that Windows holds up, a report without names

**History & undo**
- [x] Originals saved once and never overwritten. Restore one or all. Snapshots, restore points, recovery files, repair, checksums
- [x] Reads the records of version 3 and the backups of Valorant Optimizer 1.x and 2.x

**Registry Tools** (only in advanced mode)
- [x] Browse, search, filter, bookmarks, undo and redo, .reg import and export. Protected areas are read only
- [~] Only empty keys can be deleted

**Packages**
- [x] Portable ZIP and installer for x64 and ARM64, with checksums and licence texts
- [~] Code signing: prepared, never run, needs a certificate
- [x] A start-up log without names, and a message when files are missing
- [ ] One crash in the window tests [has no explanation yet](docs/TEST-RESULTS.md#one-crash-without-an-explanation)

## Tried for real

**Version 4.0.0,** on virtual PCs of GitHub that are thrown away: tweaks, apps, repair of Windows, updates from older versions, and Smart App
Control. [What exactly, and the results](docs/TEST-RESULTS.md#real-changes-on-throwaway-pcs)

**3.0.0-alpha.1,** on 26 December 2026, on [the owner's PC](docs/TEST-RESULTS.md), with the owner's approval and [tests/ui/Test-Real.ps1](tests/ui/Test-Real.ps1). Each
change was made in the app, checked with Windows' own tools, undone in the app, and checked again.

| Change | Before | During | After |
| --- | --- | --- | --- |
| New registry key with one value | not there | there | not there |
| Tweak "Turn off suggestions and tips", 9 values | 3 on, 2 not set, 4 off | all off | as before |
| Retail Demo Service | Manual | Disabled | Manual |
| Scheduled task EduPrintProv | Ready | Disabled | Ready |
| Startup app of the user | on | off | on, the same 12 bytes |
| DNS of an adapter that is not connected, IPv4 and IPv6 | automatic | Quad9 | automatic |
| Game session with a test program | no preference | fast graphics card | no preference |

Exports of these settings before and after are the same, with one exception: Windows keeps an empty `NameServer` entry
for IPv6 after DNS goes back to automatic. It means "automatic". Windows declined a restore point, because one from the
last 24 hours was there, and RemedyOS said so.

The installer was tried for real on the same day, with the owner's approval and
[tests/Test-Installer.ps1](tests/Test-Installer.ps1) `-Install`: install, start the app in the sandbox, repair, update to a
higher version, refuse the older one, remove. Its folder can only be changed by administrators. After removing it, the
folder, the shortcut and the entry in the list of apps were gone. Saved originals, preferences and startup entries were as
before. The pages of the installer were opened up to the last click before installing.

## Limits

- **No processor temperature.** Windows gives it only to kernel drivers. The usual ones are blocked by Memory
  Integrity or by anti-cheat, so RemedyOS does not install one and says "not available".
- **Roblox** has no program path that stays the same, so it gets no graphics card preference. No FastFlags are offered,
  because Roblox accepts only a short list and nothing shows that those raise FPS.
- **Shader cache size** can only be set in the graphics driver's own program. RemedyOS can empty the cache, not size it.
- **Microsoft Edge** is not removed. It has its own uninstaller where Microsoft offers one.
- **Windows start times** are in a log that only administrators may read.
- **Settings by policy for one account** are not offered, because normal accounts may not write there.
- **Recovery files are not signed.** RemedyOS cannot tell whether someone edited one. It takes only settings it could change
  itself, and shows them first.
- **Portable version:** its folder can be changed by any program you run, and the helper that gets administrator rights is in it.
  Version 4 checks the helper before each use, which stops other people and foreign .NET code, but not a program that already runs as
  you. The installer does not have this gap. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#administrator-rights)
- **Installer tool:** WiX 5 gets no more fixes since February 2026. Newer versions come with a maintenance fee agreement.
- On Windows `RemedyOs.exe` and `remedyos.exe` are the same name, so the command line tool is `remedyos-cli.exe`.

## Name

The project was planned as WinPulse. It became **RemedyOS** on 25 December 2026, because about 15 GitHub projects are
called WinPulse and two of them are Windows optimizers. The branch `winpulse-v2` kept its name.

RemedyOS on that day: no Windows tool with this name was found. A small project called "Remedy OS" (Android and home
concept) exists on GitHub, and "Remedy" is used by Remedy Entertainment and BMC. No trademark register was searched.

## Open decisions

- **Code signing,** which needs a certificate in the owner's name.
