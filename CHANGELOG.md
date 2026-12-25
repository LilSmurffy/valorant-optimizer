# Changelog

## 3.0.0-alpha.1 - not released

Valorant Optimizer becomes **RemedyOs** (planned as WinPulse): a native Windows app for more than one game. See [ROADMAP.md](ROADMAP.md) for
what is still missing.

New

- App with Dashboard, Optimize, Games, Benchmark, Recovery and Settings, in dark and light
- Command line tool `remedyos-cli.exe`, and a sandbox mode that changes nothing
- Profiles: Balanced, Gaming, Aggressive, Custom. Every change is shown before it happens
- Each tweak can be restored by itself. RemedyOs notices when something else changed a value later
- Finds Steam, Epic Games and Roblox games next to Valorant
- New tweak: advertising id off
- Advice when User Account Control is off

Changed

- All seven tweaks keep their ids and values
- Only machine-wide changes get administrator rights, not the whole program
- Backups of Valorant Optimizer 1.x and 2.x are taken over, and stay untouched
- The PowerShell version moved to `legacy`

Removed

- The line that downloaded and started the program. `get.ps1` now only says where to download
- `tools\Publish.ps1`, which pushed straight to `main`. Releases are now prepared as drafts by GitHub Actions

## 2.1.0 - 2026-12-25

- Run it on any PC with one PowerShell line, which always gets the newest version
- `tools\Publish.ps1` tests and publishes a new version to GitHub in one step

## 2.0.0 - 2026-12-25

- Works on other PCs: detects laptop or desktop, CPU, graphics, memory, screens and Valorant
- One launcher, `Start.cmd`, with a menu and options (`-Action`, `-Only`, `-Yes`)
- New tweaks: fast graphics card for Valorant, background recording off, Game Mode on
- Check gives advice: refresh rate, memory, battery, antivirus, cable in the wrong port
- Originals are now saved inside Windows, separately on each PC. Version 1 is upgraded automatically
- Added tests. Replaced `Optimize.ps1` and `Undo.ps1`

## 1.0.0 - 2026-12-25

- New power plan "Valorant G6KF": minimum CPU state 5%, P-core parking off, PCIe power saving off
- Processor scheduling set to Programs (it was on Background services)
- Added Undo.ps1, the FPS report and the frame-pacing test

Tried and removed:

- E-core parking off: Windows keeps this value at 4% in every plan on this PC

FPS before this version (Valorant's own logs): 273 average on 24 December, 76% of frames at 240 or faster.
FPS after: fill in after a few matches.
