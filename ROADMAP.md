# Roadmap

The state of RemedyOs against its project brief. Update this file with every change, so work can continue from here.

`[x]` works and was tested in the sandbox · `[~]` partly · `[ ]` not built. The app has no buttons for things that are not built.

Last updated: 26 December 2026, version 4.0.0-alpha.1 on the branch `feature/remedyos-4`. **Not merged and not released.** Both need
the owner's approval. The published version is 3.0.0-alpha.1.

## Phases of version 4

| | Phase | State |
| --- | --- | --- |
| 1 | Audit of this repository and the reference projects | Done: [docs/REFERENCE-AUDIT.md](docs/REFERENCE-AUDIT.md) |
| 2 | Architecture and recovery | Done: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). Checksums, single power settings, boot options, checks of the helper |
| 3 | Design and navigation | Done: 28 pages in five groups, command palette, messages, accent colors |
| 4 | Optimization engine | Done: 68 tweaks out of 134 that were looked at, see [docs/TWEAK-CATALOG.md](docs/TWEAK-CATALOG.md) |
| 5 | Recommendations from the hardware | Done, tested with made-up PCs for everything except the one real laptop |
| 6 | Gaming and power | **Done, with the limits below.** No real game was measured |
| 7 | Services, privacy, apps, network, storage | Done |
| 8 | Bad Tweak Detector | Done: 33 checks |
| 9 | Benchmarks and diagnostics | Done: [docs/BENCHMARKS.md](docs/BENCHMARKS.md) |
| 10 | Tests, measurements, packages | **Done, with one large gap:** no change was made on a real Windows. [docs/TEST-RESULTS.md](docs/TEST-RESULTS.md) |

## Next, in this order

1. **Try version 4 for real, on a test PC or a virtual one,** with the owner's approval: power settings, corrections of the detector
   and above all the boot options, removing an app and a Windows feature, "Restore everything", and the update of an installed
   version 3
2. Measure a real game, and compare with another tool
3. Pull request, review and merge, then the release of 4.0.0-alpha.1. Put the date into the changelog first
4. Code signing. It needs a certificate in the owner's name
5. Other hardware: AMD, Intel Arc, desktop PCs, Windows 10, a real ARM64 PC

## Modules

**Overview**
- [x] Dashboard: live processor, graphics, memory, storage, network, battery. Health, open tweaks and backup in one line each
- [x] System Health: protection, updates, drives, devices, crashes. No score
- [x] Recommendations with their reason. Can be hidden and shown again
- [~] Temperatures: graphics card yes, processor no (see Limits)

**Smart Optimize, Tweak Explorer, Profile Manager**
- [x] 68 tweaks with benefit, disadvantages, risk, evidence, source, conflicts, and where they were tried
- [x] Balanced, Gaming, Competitive, Performance, Battery Saver, Privacy, Minimal, and own profiles: make, copy, edit, compare, import, export
- [x] Review before every change, restore point on request, read-back afterwards, single restore
- [x] Notices what something else changed later, and says so before overwriting it

**Gaming Center**
- [x] Steam, Epic Games, Riot, Battle.net, EA app, Ubisoft Connect, Xbox app, Minecraft, Roblox, and games added by hand
- [~] For some Steam games the program stays unknown. Choose it once by hand
- [x] Sessions with settings, a power plan and slowed-down background programs of your choice. They go back when the game ends, also
  after a crash or power cut
- [~] Frame times, percentiles, hitches, use of processor, graphics and memory, with a history. Right within 1 % for a test program with a
  known pace. Not tried with a real game, DirectX 9, DirectX 12 or Vulkan
- [x] Real Valorant FPS from the game's own logs

**Power Management**
- [x] Every plan and setting, explained, with charger and battery values. Compare, copy, edit, put single settings back
- [x] Plans as files. [ ] Creating, changing and deleting a real plan was not tried for real

**CPU & Memory, GPU & Graphics, Network, Storage**
- [x] What is really set, what uses the most, page file, screens and refresh rates, shader caches, undervolting guide
- [x] Adapters, delay, jitter, lost packets, comparison of DNS servers, connection history, what TCP is set to. No TCP tweaks
- [x] Drives, health, TRIM, large files, temporary files after a preview. Nothing is ticked beforehand

**Apps & Debloat, Services, Startup, Scheduled Tasks, Windows Features**
- [x] Kinds, sizes, publisher, risk, dependencies, missing programs, what each startup program used
- [x] Protects core, security, sign-in, network, sound, input, recovery, update and anti-cheat parts
- [~] Classic programs are listed only. Their own uninstaller starts from Windows Settings

**Privacy, Windows AI, Personalization**
- [x] 23 privacy, 6 AI and 10 other tweaks, all with documentation. App permissions with links into Windows Settings
- [x] Says when a PC or an edition of Windows does not have a function

**Bad Tweak Detector**
- [x] 33 checks in ten areas. Only looks, until corrections are allowed. A correction goes through the saved originals
- [x] Leaves policies of companies alone and calls unusual values unusual, not wrong

**Benchmark Lab, System Diagnostics**
- [x] Eight tests, snapshots with rounds, median, spread, warnings, charts, JSON and CSV
- [x] Crashes, slow starts, crash files, programs that Windows holds up, a report without names

**Backup & Recovery, Change History**
- [x] Originals saved once and never overwritten. Restore one or all. Snapshots, restore points, recovery files, repair, checksums
- [x] Reads the records of version 3 and the backups of Valorant Optimizer 1.x and 2.x

**Registry Tools** (only in advanced mode)
- [x] Browse, search, filter, bookmarks, undo and redo, .reg import and export. Protected areas are read only
- [~] Only empty keys can be deleted

**Packages**
- [x] Portable ZIP and installer for x64 and ARM64, with checksums and licence texts
- [ ] Code signing
- [ ] One crash in the window tests [has no explanation yet](docs/TEST-RESULTS.md#one-crash-without-an-explanation)

## Tried for real

All of this was done with 3.0.0-alpha.1. **Version 4 has not changed anything on a real Windows yet.**

On 26 December 2026, on the PC below, with the owner's approval and [tests/ui/Test-Real.ps1](tests/ui/Test-Real.ps1). Each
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
last 24 hours was there, and RemedyOs said so.

The installer was tried for real on the same day, with the owner's approval and
[tests/Test-Installer.ps1](tests/Test-Installer.ps1) `-Install`: install, start the app in the sandbox, repair, update to a
higher version, refuse the older one, remove. Its folder can only be changed by administrators. After removing it, the
folder, the shortcut and the entry in the list of apps were gone. Saved originals, preferences and startup entries were as
before. The pages of the installer were opened up to the last click before installing.

## Limits

- **No processor temperature.** Windows gives it only to kernel drivers. The usual ones are blocked by Memory
  Integrity or by anti-cheat, so RemedyOs does not install one and says "not available".
- **Roblox** has no program path that stays the same, so it gets no graphics card preference. No FastFlags are offered,
  because Roblox accepts only a short list and nothing shows that those raise FPS.
- **Shader cache size** can only be set in the graphics driver's own program. RemedyOs can empty the cache, not size it.
- **Microsoft Edge** is not removed. It has its own uninstaller where Microsoft offers one.
- **Windows start times** are in a log that only administrators may read.
- **Settings by policy for one account** are not offered, because normal accounts may not write there.
- **Recovery files are not signed.** RemedyOs cannot tell whether someone edited one. It takes only settings it could change
  itself, and shows them first.
- **Portable version:** its folder can be changed by any program you run, and the helper that gets administrator rights is in it.
  Version 4 checks the helper before each use, which stops other people and foreign .NET code, but not a program that already runs as
  you. The installer does not have this gap. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#administrator-rights)
- **Installer tool:** WiX 5 gets no more fixes since February 2026. Newer versions come with a maintenance fee agreement.
- On Windows `RemedyOs.exe` and `remedyos.exe` are the same name, so the command line tool is `remedyos-cli.exe`.

## Name

The project was planned as WinPulse. It became **RemedyOs** on 25 December 2026, because about 15 GitHub projects are
called WinPulse and two of them are Windows optimizers. The branch `winpulse-v2` kept its name.

RemedyOs on that day: no Windows tool with this name was found. A small project called "Remedy OS" (Android and home
concept) exists on GitHub, and "Remedy" is used by Remedy Entertainment and BMC. No trademark register was searched.

## Open decisions

- **Code signing,** which needs a certificate in the owner's name.
- **Old install line.** Copies of the old `get.ps1` break when RemedyOs becomes the *latest* release, see
  [docs/MIGRATION.md](docs/MIGRATION.md).
