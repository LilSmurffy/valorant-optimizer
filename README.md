<img src="assets/RemedyOs-256.png" width="96" alt="">

# RemedyOs

**Performance. Precision. Control.**

An open-source, hardware-aware Windows performance, privacy, and optimization suite. It looks at your PC, shows what
Windows is really set to, changes only what you approve, checks every change, and can put every setting back. The
exceptions are deleted temporary files, and removed apps that Windows no longer has files for.

> **Alpha.** This page describes version 4. It is finished as a first alpha, but there is no download of it yet: the newest one is still
> version 3. Everything on screen works, but its changes were only tried in the sandbox so far, not on a real Windows.
> [What was tested](docs/TEST-RESULTS.md) and [what is missing](ROADMAP.md) are written down.

![The profiles, with what fits this PC](docs/images/optimize.png)

## What it does

**Overview**
- **Dashboard:** live processor, graphics, memory, storage, network and battery readings. If Windows does not provide
  a value, it says "not available".
- **System Health:** protection, updates, drives, crashes and devices, one fact at a time. No made-up score.
- **Recommendations:** from the hardware that was found, each with its reason.

**Optimization**
- **Smart Optimize:** the profiles Balanced, Gaming, Competitive, Performance, Battery Saver, Privacy and Minimal, and your own.
- **Gaming Center:** finds games of Steam, Epic Games, Riot, Battle.net, the EA app, Ubisoft Connect, the Xbox app, Minecraft and
  Roblox. A session changes settings only while the game runs. Measures the frame times of a running game and keeps a history.
- **Power Management:** every setting of every power plan, explained, compared, and restorable one by one.
- **CPU & Memory, GPU & Graphics, Network, Storage:** what is really set, what uses the most, delay and lost packets, DNS, large
  files, and cleaning up your own temporary files.

**Windows**
- **Apps, Services, Startup, Scheduled Tasks, Features:** switch things off or remove them one by one. RemedyOs protects what
  Windows, security and other apps need, and has no list of services to kill.
- **Privacy, Windows AI, Personalization:** settings that Microsoft documents.

**Advanced**
- **Tweak Explorer:** all [68 tweaks](docs/TWEAKS.md) with benefit, disadvantages, risk, evidence and source.
- **Bad Tweak Detector:** 33 checks for settings that do harm or nothing, such as leftovers of tweaking tools. Only looks, until
  you allow corrections.
- **Benchmark Lab:** snapshots before and after a change, and an honest answer whether anything really changed.
- **System Diagnostics:** crashes, slow starts, and a report for somebody who helps you.
- **Profile Manager,** and a careful **registry editor** that is hidden until you switch on advanced mode.

**Maintenance**
- **Backup & Recovery:** original values are saved before the first change and are never overwritten. Restore one thing or all,
  take snapshots, make restore points, or repair a damaged record. The [recovery guide](docs/RECOVERY.md) also covers a PC that no
  longer starts.

Press **Ctrl+K** anywhere to find a page, a setting or an action.

| You see every change first | Every power setting, explained |
| --- | --- |
| ![The review dialog](docs/images/review.png) | ![Power Management](docs/images/power.png) |
| **Before and after, without wishful thinking** | **A history of measured games** |
| ![The Benchmark Lab](docs/images/benchmark.png) | ![Measured games](docs/images/games.png) |

![A finding of the Bad Tweak Detector](docs/images/detector.png)

The pictures show the sandbox mode, which changes nothing in Windows. The snapshots, the measured game and the finding in them
are invented examples from the tests.

## What it never does

It does not switch off or weaken Defender, the firewall, Windows Update, User Account Control, Secure Boot, TPM, Memory Integrity,
driver signatures or anti-cheat programs. The code enforces this: it refuses to write to those registry areas, even if a tweak asked for it. It does not read or change a
game's memory, change a game's files, install or change drivers, overclock, or change voltages. It has no account, ads,
tracking or background service, and it works offline. It uses the network only when you start a connection or
DNS test, or look for a new version.

## Install

The newest download is [3.0.0-alpha.1](https://github.com/LilSmurffy/valorant-optimizer/releases/tag/v3.0.0-alpha.1),
a pre-release of version 3, which has fewer pages and tweaks than described here. All versions are under [Releases](https://github.com/LilSmurffy/valorant-optimizer/releases). GitHub marks
Valorant Optimizer 2.1.0 as "Latest" there until RemedyOs has a final version. You can also
[build version 4 yourself](docs/BUILDING.md). Each version has these files:

| File | For |
| --- | --- |
| `RemedyOs-<version>-win-x64-setup.msi` | Most people. Installs in `Program Files`, where other programs cannot change it |
| `RemedyOs-<version>-win-x64-portable.zip` | Runs from any folder. Extract all of it, then start `RemedyOs.exe` |

.NET is included in both. Before you open the file, compare its checksum with the line in `SHA256SUMS.txt`:

```powershell
Get-FileHash .\RemedyOs-*
```

The programs are not signed yet, so Windows SmartScreen may warn about them. The [user guide](docs/GUIDE.md) explains that,
updating, removing, and every page.

Start it normally, not as administrator. It asks for administrator rights only for a change that needs them.

**Coming from version 3 or Valorant Optimizer?** Your saved originals are taken over, and old backups are
left as they are. See [docs/MIGRATION.md](docs/MIGRATION.md). The last PowerShell version is in [legacy](legacy/README.md).

## Try it without changing anything

```powershell
.\RemedyOs.exe --sandbox
```

Everything works, but changes happen in memory only. The command line tool can do the same:

```powershell
.\remedyos-cli.exe status
.\remedyos-cli.exe plan --profile Gaming
.\remedyos-cli.exe apply --profile Gaming --sandbox --yes
.\remedyos-cli.exe restore --all --sandbox --yes
.\remedyos-cli.exe scan
.\remedyos-cli.exe lab take --name Before --sandbox
.\remedyos-cli.exe check
```

`.\remedyos-cli.exe --help` lists all commands. Add `--json` for output a script can read.

## Compatibility

| | State |
| --- | --- |
| Windows 11, x64 | Developed and tested on one laptop |
| Windows 10 version 2004 or newer, x64 | Should work, not tested |
| ARM64 | Installs and starts on a virtual PC of GitHub, never tried on a real one |

## How fast is RemedyOs itself?

The packaged build of 4.0.0-alpha.1 on a laptop with a Core i7-13620H and 16 GB, while a game was running:

| | Result | Goal |
| --- | --- | --- |
| Window is there | 0.8 s (median of 5 starts) | under 2 s |
| CPU, dashboard open | 0.15 % | under 0.5 % |
| CPU, minimized | 0.01 % | under 0.5 % |
| Memory of its own, as in Task Manager | 80 MB | under 150 MB |

How this was measured, and more numbers: [docs/BENCHMARKS.md](docs/BENCHMARKS.md).

## Do the tweaks make games faster?

Honestly: it depends on the PC, and there is little proof. Two of the CPU tweaks together gave 5 to 16 % more in a
*synthetic* test on one laptop. On the same laptop, comparing the whole old Valorant Optimizer power plan with Balanced
showed only 2 %, which is less than two runs of the same plan differ. No gain in a real game has been measured. Each
tweak shows its own evidence, and the app never promises a number. To test it yourself, measure the same
place in the same game before and after in the Gaming Center.

## More

[User guide](docs/GUIDE.md) · [All tweaks](docs/TWEAKS.md) · [Tweaks that were left out, and why](docs/TWEAK-CATALOG.md) ·
[Undo and recover](docs/RECOVERY.md) · [Architecture](docs/ARCHITECTURE.md) · [Measuring](docs/BENCHMARKS.md) ·
[Test results](docs/TEST-RESULTS.md) · [Reference audit](docs/REFERENCE-AUDIT.md) · [Roadmap](ROADMAP.md) ·
[Build and release](docs/BUILDING.md) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md) ·
[Changelog](CHANGELOG.md) · [Licence: MIT](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md)

RemedyOs is not affiliated with Microsoft, Riot Games or any other company named here.
