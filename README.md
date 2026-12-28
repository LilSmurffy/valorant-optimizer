<img src="assets/RemedyOs-256.png" width="96" alt="">

# RemedyOS

**Performance. Precision. Control.**

A free, open-source toolbox for Windows 10 and 11. It installs and updates your apps, looks at your PC, shows what Windows is really set to,
and changes only what you approve. Every change is checked, and every setting can go back.

[Download](https://github.com/LilSmurffy/valorant-optimizer/releases/latest) · [User guide](docs/GUIDE.md) ·
[What was tested](docs/TEST-RESULTS.md) · [What changed](CHANGELOG.md)

![The App Center](docs/images/app-center.png)

## What it does

**App Center**
- [289 apps](docs/GUIDE.md#app-center) in 19 categories, each with its publisher and what it is for. Install, update or remove several in one go.
- Everything goes through **Windows Package Manager** by Microsoft, which checks each file. RemedyOS downloads no installers itself, and
  cannot switch that check off.
- Shows source, version, publisher and administrator prompts *before* anything happens, one result for each app afterwards, and tries again
  only what failed. Save your own list, and take it to another PC.

**This PC**
- **Home and System Health:** what is in the PC, live readings, protection, updates, drives and crashes. No made-up score. If Windows does not
  provide a value, it says "not available".
- **Displays & Graphics, Sound, Devices, Network, Storage, Firmware & Security:** what is really set, what it means, and where to change it.

**Performance**
- **Smart Optimize:** the presets Balanced, Gaming, Competitive, Performance, Battery Saver, Privacy and Minimal, and your own.
- **Gaming Center:** finds games of nine launchers and starts them the normal way. A session changes settings only while the game
  runs. Measures real frame times and compares recordings.
- **Power Management:** every setting of every power plan, explained, compared, and restorable one by one.
- **Benchmark Lab:** before and after, and an honest answer whether anything really changed.

**Windows**
- **Apps, Services, Startup, Scheduled Tasks, Features:** switch things off or remove them one by one. RemedyOS protects what
  Windows, security and other apps need, and has no list of services to kill.
- **Privacy, Windows AI, Personalization:** settings that Microsoft documents.

**Advanced and Recovery**
- **Tweak Explorer:** all [73 tweaks](docs/TWEAKS.md) with benefit, disadvantages, risk, evidence and source.
- **Bad Tweak Detector:** 33 checks for settings that do harm or nothing, such as leftovers of tweaking tools.
- **Windows Tools:** lets Windows check and repair its own files, and opens 30 tools that are hard to find.
- **Backup & Recovery:** original values are saved before the first change and are never overwritten. Restore one thing or all. The
  [recovery guide](docs/RECOVERY.md) also covers a PC that no longer starts.

Press **Ctrl+K** anywhere to find a page, a setting or an action.

| You see every change first | Windows repairs itself, with a real result |
| --- | --- |
| ![The review dialog](docs/images/review.png) | ![Windows Tools](docs/images/tools.png) |
| **Every power setting, explained** | **A finding of the Bad Tweak Detector** |
| ![Power Management](docs/images/power.png) | ![The detector](docs/images/detector.png) |

The pictures show the sandbox mode, which changes nothing in Windows. The finding is an invented example from the tests.

## What it never does

- It does not switch off or weaken Defender, SmartScreen, Smart App Control, the firewall, Windows Update, User Account Control, Secure
  Boot, TPM, Memory Integrity, driver signatures or anti-cheat programs. The code enforces this: it refuses to write to those registry
  areas, even if a tweak asked for it.
- It does not read or change a game's memory, change a game's files, install drivers, overclock, or change voltages.
- It has no account, ads, tracking or background service. It works offline, except for what needs the internet: the App Center when you
  search, install or look for updates, connection tests that you start, and the check for a new version. [All of it in one table](docs/GUIDE.md#what-goes-online)

## Install

Get the newest version from [Releases](https://github.com/LilSmurffy/valorant-optimizer/releases/latest):

| File | For |
| --- | --- |
| `RemedyOs-<version>-win-x64-setup.msi` | Most people. Installs in `Program Files`, where other programs cannot change it |
| `RemedyOs-<version>-win-x64-portable.zip` | Runs from any folder. Extract all of it, then start `RemedyOs.exe` |
| The same with `arm64` | Windows on ARM |

.NET is included. Before you open the file, compare its checksum with the line in `SHA256SUMS.txt` on the same page:

```powershell
Get-FileHash .\RemedyOs-*
```

Start it normally, not as administrator. It asks for administrator rights only for a change that needs them.

> **Not signed yet.** The programs do not carry the signature of a publisher, so SmartScreen may warn about them. On a PC with **Smart App
> Control** switched on, Windows does not let them start at all, and the installer says so before it installs anything. Please leave your
> protection on: [what each message means](docs/GUIDE.md#when-windows-blocks-remedyos).

**Coming from version 3, a preview of version 4, or Valorant Optimizer?** Install over it. Your saved originals are taken over. See
[docs/MIGRATION.md](docs/MIGRATION.md). The last PowerShell version is in [legacy](legacy/README.md).

## Try it without changing anything

```powershell
.\RemedyOs.exe --sandbox
```

Everything works, but changes happen in memory only, and the App Center installs nothing. The command line tool can do the same:

```powershell
.\remedyos-cli.exe status
.\remedyos-cli.exe apps list browser
.\remedyos-cli.exe apps install Mozilla.Firefox --sandbox --yes
.\remedyos-cli.exe plan --profile Gaming
.\remedyos-cli.exe apply --profile Gaming --sandbox --yes
.\remedyos-cli.exe restore --all --sandbox --yes
```

`.\remedyos-cli.exe --help` lists all commands. Add `--json` for output a script can read.

## Compatibility

| | State |
| --- | --- |
| Windows 11, x64 | Developed on one laptop with an Intel processor and NVIDIA graphics, in the sandbox |
| Windows Server 2025, x64 | Tweaks, apps, repair and updates tested with real changes, on virtual PCs of GitHub |
| Windows 11, ARM64 | Tweaks and apps tested with real changes on virtual PCs of GitHub, never on a physical one |
| Windows 10 version 2004 or newer, x64 | Should work, not tested |

Not tried: AMD Ryzen processors, AMD graphics, Intel Arc, and desktop PCs. [Everything that was and was not tested](docs/TEST-RESULTS.md)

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

RemedyOS is not affiliated with Microsoft, Riot Games or any other company named here.
