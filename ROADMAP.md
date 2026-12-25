# Roadmap

The state of RemedyOs against its project brief. Update this file with every change, so work can continue from here.

`[x]` works and was tested · `[~]` partly · `[ ]` not built. The app has no buttons for things that are not built.

Last updated: 25 December 2026, version 3.0.0-alpha.1, branch `winpulse-v2`.

## Phases

| | Phase | State |
| --- | --- | --- |
| 1 | Audit the old project | Done: [docs/LEGACY-AUDIT.md](docs/LEGACY-AUDIT.md) |
| 2 | Brand and migration strategy | Done: [docs/MIGRATION.md](docs/MIGRATION.md) |
| 3 | Optimization engine | Done for registry and power-plan tweaks. Services, tasks and apps need new kinds of steps |
| 4 | Desktop interface | Done for the six pages that exist |
| 5 | All application modules | **About a third.** See the list below |
| 6 | Connect the interface to Windows | Done for everything that exists. Nothing is simulated outside the sandbox |
| 7 | Backup, recovery, safeguards | Done for tweaks. Restore points, services and tasks are missing |
| 8 | Test and measure | Done for what exists, on one PC. See "Not tested" |
| 9 | Documentation, packages, GitHub workflows | Portable ZIP and docs done. No installer. Workflows were written but have never run |
| 10 | Pull request | Not started |

## Modules

**Dashboard**
- [x] Live CPU, GPU, memory, video memory, storage, network, battery, with short charts
- [x] Specifications, Windows build, applied tweaks, advice, backup state
- [~] Temperatures: graphics card yes, processor no (see Limits)

**Smart Optimization**
- [x] Balanced, Gaming, Aggressive, Custom. Dry run, preview, risk, compatibility, read-back after applying
- [x] 8 tweaks: the 7 from Valorant Optimizer with the same ids, plus the advertising id
- [ ] A separate approval for higher-risk tweaks. All 8 of today's tweaks are low risk
- [ ] More tweaks, each with a vendor source and a measurement

**Gaming Center**
- [x] Finds Riot, Steam, Epic Games and Roblox games. Fast graphics card per game. Game Mode. Background recording
- [x] Real Valorant FPS from the game's own logs
- [ ] Minecraft and Overwatch detection. Games added by hand. Picking the program file of other Steam games
- [ ] Per-game profiles. Temporary sessions that restore themselves when the game closes
- [ ] Frame times and 1% lows in any game (planned with PresentMon, which reads Windows events and not the game)

**CPU and Memory**
- [x] P-core, E-core and X3D rules. Minimum processor state. Core parking on Intel hybrid processors
- [ ] A page of its own, page file, memory use, background processes, battery profile

**GPU**
- [x] Detection, driver version, load, video memory, temperature, refresh-rate advice
- [ ] A page of its own, HAGS, shader cache, undervolting guide

**Backup and Recovery**
- [x] Originals saved once and never overwritten. Restore one or all. History. Export as JSON and .reg. Command line
- [x] Import from Valorant Optimizer 1.x and 2.x
- [ ] System restore points, service and task backups

**Benchmark**
- [x] Synthetic CPU frame pacing, comparison of two power plans, Valorant FPS
- [ ] GPU, memory, storage, network, idle use, startup, temperatures

**Privacy**
- [~] Advertising id only

**Settings**
- [x] Theme, refresh time, log, about and licence
- [ ] Profile import and export, update check, advanced mode

**Not started**
- [ ] Debloater
- [ ] Services and Startup
- [ ] Network
- [ ] Storage and Cleanup
- [ ] Registry Manager

**Packages**
- [x] Portable ZIP for x64, with SHA-256 checksum and licence texts
- [~] ARM64 builds, but was never started
- [ ] Installer or MSIX, code signing

## Next, in this order

1. Decisions by the owner: licence, pushing the branches
2. Try one real apply and restore on a PC, with approval, and the administrator prompt on a PC where it is on
3. Temporary game sessions and games added by hand
4. Services and Startup (the engine gets service, task and startup steps, with backup)
5. Debloater, then Storage and Cleanup (both need clear "cannot be undone" warnings)
6. Network, Privacy, CPU and Memory, GPU pages
7. Registry Manager
8. Wider benchmarks, installer
9. Pull request to `main`

## Not tested

Tested on real hardware: one laptop (GIGABYTE G6 KF, Core i7-13620H, RTX 4060, Windows 11 26H2, x64).
Every other PC in the tests is **made up** and only checks the rules.

- Applying or restoring for real. All apply and restore tests ran in memory
- The administrator prompt. User Account Control is off on the test PC, so Windows never shows it there. Starting
  the helper and reading its result is tested
- `bench --compare`, the Export and Open log folder buttons
- Windows 10, ARM64, AMD processors, AMD and Intel graphics cards, desktop PCs, more than one screen
- The GitHub workflows, and the interface test on GitHub's machines
- Screen readers by ear. The interface test uses the same Windows interface they use

## Limits

- **No processor temperature.** Windows gives it only to kernel drivers. The usual ones are blocked by Memory
  Integrity or by anti-cheat, so RemedyOs does not install one and says "not available".
- **Roblox** has no program path that stays the same, so it gets no graphics card preference. No FastFlags are offered.
- **Portable version:** its folder can be changed by any program you run, and the helper that gets administrator
  rights is in it. An installer in `Program Files` will close this gap.
- On Windows `RemedyOs.exe` and `remedyos.exe` are the same name, so the command line tool is `remedyos-cli.exe`.

## Name

The project was planned as WinPulse. It became **RemedyOs** on 25 December 2026, because about 15 GitHub projects are
called WinPulse and two of them are Windows optimizers. The branch `winpulse-v2` kept its name.

RemedyOs on that day: no Windows tool with this name was found. A small project called "Remedy OS" (Android and home
concept) exists on GitHub, and "Remedy" is used by Remedy Entertainment and BMC. No trademark register was searched.

## Open decisions

- **Licence.** MIT is proposed. The Windows App SDK terms do not go together with the GPL.
- **Old install line.** Copies of the old `get.ps1` break when RemedyOs becomes the *latest* release, see
  [docs/MIGRATION.md](docs/MIGRATION.md).
