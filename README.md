<img src="assets/RemedyOs-256.png" width="96" alt="">

# RemedyOS

**Performance. Precision. Control.**

A free, open-source toolbox for Windows 10 and 11. It looks at your PC, tells you what you could change and why, changes only what you approve,
and puts it back when you want.

[Download](https://github.com/LilSmurffy/valorant-optimizer/releases/latest) · [User guide](docs/GUIDE.md) ·
[What was tested](docs/TEST-RESULTS.md) · [What changed](CHANGELOG.md)

> **This page describes 4.1, which is a preview.** The download above is 4.0.0, the newest final version, and [this is its page](https://github.com/LilSmurffy/valorant-optimizer/tree/v4.0.0).
> Previews are in the [list of all releases](https://github.com/LilSmurffy/valorant-optimizer/releases), marked "Pre-release". The cleanup of 4.1 was really tried on
> [one release of Windows](docs/WINDOWS-COMPATIBILITY.md) only, and no driver was installed on real hardware yet. Updates inside RemedyOS,
> drivers from NVIDIA and Intel, installer files of your own, and the new look came after the last preview, and are in no release yet.

![Home after a scan](docs/images/home.png)

## Where to start

1. **Scan my PC.** Reads for a few seconds. Changes nothing.
2. **Say what you use,** such as Game Pass, Bluetooth or printing. It stays.
3. **Review.** Every change with what stops, what is lost, and the way back. Untick what you want to keep.
4. **Apply,** and undo it whenever you like.

| The review, before anything happens | A game, with or without its own profile |
| --- | --- |
| ![The review of a cleanup](docs/images/cleanup-review.png) | ![Games](docs/images/games.png) |
| **Drivers, updated here** | **Every change can be found and undone** |
| ![Drivers](docs/images/drivers.png) | ![Restore and backups](docs/images/recovery.png) |

The pictures show the sandbox mode, which changes nothing in Windows. Graphics chips, offers and the game are invented for the tests.

## What it does

**Optimize**
- **Clean up Windows:** suggests apps, startup programs, services, tasks and settings that you may not need. [86 rules](docs/CLEANUP.md), seven goals and your own presets. Apps are never
  ticked for you, and nothing runs that you did not approve.
- **Telemetry & diagnostics:** what Windows and your apps send, who decided that, and what you can turn down.
- **Everyday settings:** profiles such as Balanced, Gaming, Competitive and Battery Saver, made of [73 tweaks](docs/TWEAKS.md) with their evidence.
- **Power, Privacy, Personalization, Windows AI:** every setting explained, with a way back for each.

**Apps**
- **App Center:** [289 apps](docs/GUIDE.md#app-center) in 19 categories. Install, update or remove several in one go. Everything goes through **Windows Package Manager** by
  Microsoft, which checks each file. RemedyOS cannot switch that check off.
- **Your own files:** install several EXE, MSI and MSIX files in one go, without their windows. You see who signed each one first.
- **Installed apps:** remove what you do not use. RemedyOS protects what Windows, security and other apps need.

**Gaming**
- Finds games of ten launchers and starts them the normal way. **Play with profile** changes settings only while the game runs.
- Measures real frame times, and says honestly whether a change did anything.

**Drivers**
- Finds newer drivers for graphics, Wi-Fi, Bluetooth, sound, network and chipset, and installs them with one button. They come from Windows Update, NVIDIA and Intel, and nowhere else.
- Only the driver, a minimal set, or everything: you decide what a package of NVIDIA or Intel brings along.
- Makes a restore point first, looks afterwards whether the device really works, and can go back to the old driver.

**History & undo**
- Original values are saved before the first change and are never overwritten. Restore one thing or all. The [recovery guide](docs/RECOVERY.md) also covers a PC that no longer starts.

**Advanced tools**
- Services, startup, tasks, features, sound, devices, network, storage, firmware, a detector for bad tweaks, crash reports, and 30 tools of Windows that are hard to find.

Press **Ctrl+K** anywhere and type what you want to do. The names of earlier versions work too.

## What it never does

- It does not switch off or weaken Defender, SmartScreen, Smart App Control, the firewall, Windows Update, User Account Control, Secure
  Boot, TPM, Memory Integrity, driver signatures or anti-cheat programs. The code enforces this: it refuses to write to those registry
  areas, even if a tweak asked for it.
- It does not read or change a game's memory, change a game's files, overclock, or change voltages.
- It never installs a driver by itself or as a part of something else. You see the list and approve it first.
- It does not delete parts of Windows by force, take ownership of files, block addresses, or run scripts from the internet.
- It has no account, ads, tracking or background service. It works offline, except for what needs the internet: the App Center when you
  search, install or look for updates, the check for drivers, connection tests that you start, and the updates of RemedyOS itself. [All of it in one table](docs/GUIDE.md#what-goes-online)

## Install

Get the newest final version from [Releases](https://github.com/LilSmurffy/valorant-optimizer/releases/latest), or a preview from the
[list of all releases](https://github.com/LilSmurffy/valorant-optimizer/releases):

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

**Coming from an earlier version or from Valorant Optimizer?** Install over it. Your saved originals are taken over.
[Where every page is now](docs/MIGRATION.md#where-the-pages-are-now). The last PowerShell version is in [legacy](legacy/README.md).

## Try it without changing anything

```powershell
.\RemedyOs.exe --sandbox
```

Everything works, but changes happen in memory only, and the App Center installs nothing. The command line tool can do the same:

```powershell
.\remedyos-cli.exe status
.\remedyos-cli.exe cleanup --preset Balanced
.\remedyos-cli.exe drivers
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
| Windows 11 25H2, ARM64 | Cleanup, tweaks and apps tested with real changes on virtual PCs of GitHub, never on a physical one |
| Windows Server 2025 and 2022, x64 | Tweaks tested with real changes, on 2025 also apps, repair and updates, on virtual PCs of GitHub. The cleanup is not for servers |
| Windows 10 version 2004 or newer, x64 | Should work, not tested. The cleanup has rules for 22H2 only |

The cleanup is written for six releases of Windows and was really tried on one: [one row for each](docs/WINDOWS-COMPATIBILITY.md). Installing a driver
was only tried with invented offers. Not tried: AMD Ryzen processors, AMD graphics, Intel Arc, and desktop PCs. [Everything that was and was not tested](docs/TEST-RESULTS.md)

## Do the tweaks make games faster?

Honestly: it depends on the PC, and there is little proof. Two of the CPU tweaks together gave 5 to 16 % more in a
*synthetic* test on one laptop. On the same laptop, comparing the whole old Valorant Optimizer power plan with Balanced
showed only 2 %, which is less than two runs of the same plan differ. No gain in a real game has been measured. Each
tweak shows its own evidence, and the app never promises a number. To test it yourself, measure the same
place in the same game before and after on the page Games.

## More

[User guide](docs/GUIDE.md) · [All tweaks](docs/TWEAKS.md) · [All cleanup rules](docs/CLEANUP.md) · [Tweaks that were left out, and why](docs/TWEAK-CATALOG.md) ·
[Undo and recover](docs/RECOVERY.md) · [Architecture](docs/ARCHITECTURE.md) · [Measuring](docs/BENCHMARKS.md) ·
[Test results](docs/TEST-RESULTS.md) · [Windows versions](docs/WINDOWS-COMPATIBILITY.md) · [Usability test](docs/USABILITY-TEST.md) · [Reference audit](docs/REFERENCE-AUDIT.md) · [Roadmap](ROADMAP.md) ·
[Build and release](docs/BUILDING.md) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md) ·
[Changelog](CHANGELOG.md) · [Licence: MIT](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md)

RemedyOS is not affiliated with Microsoft, Riot Games or any other company named here.
