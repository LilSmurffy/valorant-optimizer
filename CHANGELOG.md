# Changelog

## 3.0.0-alpha.1 - not released

Valorant Optimizer becomes **RemedyOs** (planned as WinPulse): a native Windows app for more than one game. See [ROADMAP.md](ROADMAP.md) for
what is still missing.

New

- App with 14 pages, in dark and light: Dashboard, Optimize, Games, Processor and memory, Graphics, Storage, Network, Apps,
  Startup and services, Privacy, Registry (advanced mode), Benchmark, Recovery and Settings
- Command line tool `remedyos-cli.exe`, and a sandbox mode that changes nothing
- An installer, and a portable version with the same files. See the [user guide](docs/GUIDE.md) and the
  [list of all tweaks](docs/TWEAKS.md)
- Profiles: Balanced, Gaming, Aggressive, Custom. Every change is shown before it happens
- Each tweak can be restored by itself. RemedyOs notices when something else changed a value later
- Finds Steam, Epic Games, Battle.net, Minecraft and Roblox games next to Valorant, also Roblox started through launchers
  such as Froststrap and Bloxstrap. Other games can be added by hand
- Game sessions: settings that go back by themselves when the game ends
- Frame times and 1% lows of a running game, from Windows' own events
- 13 new tweaks: 12 for privacy, and hardware-accelerated graphics scheduling. Those above low risk need an extra tick
- Services, scheduled tasks, startup apps, Windows features, Store apps, DNS, page file and single registry values. Each
  change is shown first, and the original is saved
- Vanguard, Easy Anti-Cheat, BattlEye and Windows Security cannot be switched off: not their services, not their startup entries
- Removes only the user's own temporary files, after showing what they are
- Snapshots, Windows restore points, profile files, and an update check that is off by default
- Recovery files can be imported again, and list the commands to go back without RemedyOs. A saved power plan can be imported
- A damaged or deleted record of originals is noticed, blocks changes, and can be repaired
- A check whether every saved original can go back, and a tick for a restore point before risky changes
- Tests for processor, memory, storage, graphics, connection and idle use, which say so when a difference is only noise.
  The graphics test does exact arithmetic, so that a driver cannot shorten it
- Advice when User Account Control is off

Changed

- All seven tweaks keep their ids and values
- Originals are written to the drive and read back before the first change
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
