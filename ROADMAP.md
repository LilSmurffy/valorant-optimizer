# Roadmap

The state of RemedyOs against its project brief. Update this file with every change, so work can continue from here.

`[x]` works and was tested · `[~]` partly · `[ ]` not built. The app has no buttons for things that are not built.

Last updated: 26 December 2026 (all phases done), version 3.0.0-alpha.1.

## Phases

| | Phase | State |
| --- | --- | --- |
| 1 | Audit the old project | Done: [docs/LEGACY-AUDIT.md](docs/LEGACY-AUDIT.md) |
| 2 | Brand and migration strategy | Done: [docs/MIGRATION.md](docs/MIGRATION.md) |
| 3 | Optimization engine | Done: registry and power-plan tweaks, services, tasks, startup apps, Windows features, apps, DNS, page file, single registry values |
| 4 | Desktop interface | Done: 14 pages |
| 5 | All application modules | **Done, with the limits below.** Every module has an engine and a page |
| 6 | Connect the interface to Windows | **Done.** Everything on screen comes from this PC. Seven real changes were made and undone through the app, see "Tried for real" |
| 7 | Backup, recovery, safeguards | **Done, with the limits below.** Guide: [docs/RECOVERY.md](docs/RECOVERY.md). Single restores were tried for real. Everything else was tried in memory only, see "Not tested" |
| 8 | Test and measure | **Done on one PC.** Clean build, code analysis, all unit and window tests on the packaged build, all benchmarks, and measurements. What was not tried for real is under "Not tested" |
| 9 | Documentation, packages, GitHub workflows | **Done, with the limits below.** Portable ZIP, installer, checksums, release drafts, user guide. The tests, the packages and the release workflow pass on GitHub |
| 10 | Pull request | **Done.** Merged into `main` on 26 December 2026, with the owner's approval |

## Modules

**Dashboard**
- [x] Live CPU, GPU, memory, video memory, storage, network, battery, with short charts
- [x] Specifications, Windows build, applied tweaks, advice, backup state
- [~] Temperatures: graphics card yes, processor no (see Limits)

**Smart Optimization**
- [x] Balanced, Gaming, Aggressive, Custom. Dry run, preview, risk, compatibility, read-back after applying
- [x] 20 tweaks. The 7 from Valorant Optimizer kept their ids
- [x] Tweaks above low risk need an extra tick before they can be applied
- [ ] More tweaks, each with a vendor source and a measurement

**Gaming Center**
- [x] Finds Riot, Steam, Epic Games, Battle.net (Overwatch), Minecraft and Roblox games, also Roblox through other launchers. Other games can be added by hand
- [~] Of most Steam games RemedyOs knows only the name, because Steam does not say which program is the game. Add those by hand
- [x] Fast graphics card per game. Own session settings per game
- [x] Sessions: settings that last until the game ends, then go back by themselves
- [x] Real Valorant FPS from the game's own logs
- [~] Frame times and 1% lows of a running game, from Windows' own events. Needs administrator rights. Right within 1 %
  for a DirectX 11 test program with a known pace. Not tried with a real game, DirectX 9, DirectX 12 or Vulkan

**CPU and Memory**
- [x] What the power plan really says, on charger and battery. P-core, E-core and X3D rules, core parking
- [x] Memory use, the programs that use the most, page file (automatic or fixed)

**GPU**
- [x] Cards, driver, load, video memory, temperature, screens and refresh rates, hardware scheduling
- [x] Undervolting guide. It explains, and changes nothing
- [ ] Shader cache size (see Limits)

**Debloater** (page "Apps")
- [x] Store apps, apps for new accounts, Windows features. Suggestions, warnings, and what must stay
- [~] A removed Store app can come back from the Recovery page, but only while Windows still has its files. Otherwise
  RemedyOs says so and points to the Store
- [~] Classic programs are listed only. Their own uninstaller starts from Windows Settings

**Services and Startup**
- [x] Startup apps, services, scheduled tasks. Explains them, protects core, security and anti-cheat parts, restores each one
- [x] Snapshot of everything, and going back to it

**Privacy**
- [x] 12 settings Microsoft documents. Defender, SmartScreen and updates are not among them

**Network**
- [x] Adapters, delay, jitter and lost packets, DNS per adapter. No TCP tweaks, no promise of a lower ping

**Storage and Cleanup**
- [x] Drives, health, TRIM, what fills a folder, Recycle Bin
- [x] Cleans the user's own temporary data after a list and a tick. Windows' own files are left to Windows Settings

**Registry Manager** (only in advanced mode)
- [x] Browse, search, filter, bookmarks, undo and redo, .reg import and export. Protected areas are read only
- [~] Only empty keys can be deleted

**Benchmark**
- [x] Processor, memory, storage, graphics, frame pacing, connection, idle use, Windows start times, two power plans
- [x] Compares with the last run, and says so when the difference is only noise

**Backup and Recovery**
- [x] Originals saved once and never overwritten. Restore one or all. History. Export as JSON and .reg
- [x] Snapshots of services, tasks, startup apps, features, DNS, page file and the registry values of all tweaks. Compare, go back
- [x] Import from Valorant Optimizer 1.x and 2.x
- [x] A damaged or deleted record is noticed, blocks changes, and can be repaired from the copy before the last change
- [x] Recovery files can be imported again. Every entry is checked, and an original that is still there is never replaced
- [x] Check that every saved original can go back
- [x] Restore points: list, make, and make one before a risky change. Without one, that change does not happen
- [~] Power plan as a file: saving was tried for real, importing was not
- [x] Everything also on the command line: `check`, `repair`, `restore`, `snapshot`, `export`, `import-recovery`, `export-plan`, `import-plan`

**Safeguards**
- [x] Originals are on the drive before the first change, and are read back. If that fails, nothing changes
- [x] The per-user record can only lead to per-user changes, also when RemedyOs runs with administrator rights
- [x] A value changed by a tweak and by hand has one original, whichever came first
- [x] Protected areas also cover Safe Mode, SmartScreen, protection against attacks, and keys that can stop or replace programs
- [x] Files for the administrator helper are tied to what the user approved, and Windows' own libraries come only from System32

**Settings**
- [x] Theme, refresh time, start page, advanced mode, log, profile export and import, update check (off by default)

**Packages**
- [x] Portable ZIP for x64, with SHA-256 checksum and licence texts
- [~] ARM64 was installed, started, repaired and removed on a virtual PC of GitHub. Never tried on a real ARM64 PC
- [x] Installer (MSI) for x64 and ARM64: `Program Files`, Start menu, repair, update, remove. No MSIX, see [docs/BUILDING.md](docs/BUILDING.md)
- [ ] Code signing. It needs a certificate in the owner's name

## Next, in this order

1. Install the published [3.0.0-alpha.1](https://github.com/LilSmurffy/valorant-optimizer/releases/tag/v3.0.0-alpha.1) on a real PC.
   It was published on 26 December 2026 with the owner's approval, after tests on virtual PCs of GitHub only
2. Try for real, with approval: removing an app, a Windows feature, the power plan and importing one, repairing a damaged
   record, "Restore everything". And the administrator prompt, on a PC where it is on
3. Code signing

## Tried for real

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

## Measured

On 26 December 2026 on the PC below, packaged x64 build, in the sandbox. "Busy" means that a game and other programs used
about half of the processor.

| What | Target | Quiet PC | Busy PC |
| --- | --- | --- | --- |
| Processor use, dashboard open with live charts | under 1 % | 0.08 % | 0.34 % |
| Processor use, minimized | under 1 % | 0.02 % | 0.02 % |
| Memory of its own (private working set) | under 150 MB | 68 MB. With Windows files shared with other programs: 196 MB | 69 MB and 190 MB |
| Window is there (middle of 5 starts) | fast | 0.5 s, live readings after 1.4 s | 1.2 s and 2.2 s |
| All pages opened four times | no growth | not repeated | handles stay at about 1,510. Private memory 201, 225, 229, 245 MB |

How far runs of the same benchmark were apart:

- **One core:** 4 to 8 % on the quiet PC, about 20 % on the busy one. So close games before you compare
- **Graphics:** the three runs of one test are at most 1.1 % apart. The NVIDIA chip got 8 % less when other benchmarks ran
  right before. Before a fix in this phase, the first test after an update rated the Intel chip four times too low, and
  every later one gave more than that chip can do
- **Two power plans,** in the synthetic frame pacing test: Balanced 470 and 495 frames/s, the old
  Valorant Optimizer plan 467 and 519. The averages, 483 and 493, are 2 % apart, which is only noise. Afterwards, the
  active plan and all values of both plans were as before

## Not tested

Tested on real hardware: one laptop (GIGABYTE G6 KF, Core i7-13620H, RTX 4060, Windows 11 26H2, x64).
Every other PC in the tests is **made up** and only checks the rules.

- **These changes for real:** power plan tweaks, removing apps, Windows features, page file, cleaning, everything that
  needs a restart, and "Restore everything". They were only tried in the sandbox, in memory
- **Recovery for real:** repairing a record, importing a recovery file or a power plan, going back to a snapshot, a power
  cut in the middle of a change, Safe Mode, and Windows' System Restore. The first four were tried in memory, with
  records that were damaged on purpose
- Whether a disabled service stays off after a restart. Windows showed the new state, but the PC was not restarted
- The administrator prompt. User Account Control is off on the test PC, so Windows never shows it there. Starting
  the helper and reading its result is tested
- The button and command that compare two power plans. The code behind them switched two real plans, also when stopped
  in the middle, but the button needs a power tweak that was applied for real first
- The Export recovery files button, which is off in the sandbox, and the Open log folder button. Writing the files is
  covered by unit tests
- Buttons that open a part of Windows, such as Task Manager or System Restore
- ARM64 on a real PC. On a virtual one of GitHub, only the installer and the basic window test were tried
- Windows 10, AMD processors, AMD graphics, Intel Arc cards, desktop PCs
- The published files of 3.0.0-alpha.1 on a real PC. The installer test on this PC used packages that were built here
- Screen readers by ear. The interface test uses the same Windows interface they use

## Limits

- **No processor temperature.** Windows gives it only to kernel drivers. The usual ones are blocked by Memory
  Integrity or by anti-cheat, so RemedyOs does not install one and says "not available".
- **Roblox** has no program path that stays the same, so it gets no graphics card preference. No FastFlags are offered,
  because Roblox accepts only a short list and nothing shows that those raise FPS.
- **Shader cache size** can only be set in the graphics driver's own program. RemedyOs can empty the cache, not size it.
- **Microsoft Edge** is not removed. It has its own uninstaller where Microsoft offers one.
- **Windows start times** are in a log that only administrators may read.
- **Recovery files are not signed.** RemedyOs cannot tell whether someone edited one. It takes only settings it could change
  itself, and shows them first.
- **Portable version:** its folder can be changed by any program you run, and the helper that gets administrator
  rights is in it. The installer does not have this gap.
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
