<img src="assets/RemedyOs-256.png" width="96" alt="">

# RemedyOs

**Performance. Precision. Control.**

An open-source, hardware-aware Windows performance, privacy, and optimization suite. It looks at your PC, shows what
Windows is really set to, changes only what you approve, checks every change, and can put every setting back. The
exceptions are deleted temporary files, and removed apps that Windows no longer has files for.

> **Alpha.** All planned modules are built. Seven kinds of changes were made and undone on one real PC. All others were
> only tried in the sandbox. The [roadmap](ROADMAP.md) lists what works, what does not, and what was not tested.

![Dashboard with live readings](docs/images/dashboard.png)

## What it does

- **Dashboard:** live processor, graphics, memory, storage, network and battery readings. If Windows does not provide
  a value, it says "not available".
- **Optimize:** the profiles Balanced, Gaming, Aggressive and Custom. Each tweak shows its risk, the evidence for it, and
  a link to the vendor's documentation.
- **Games:** finds games of Riot, Steam, Epic Games, Battle.net, Minecraft and Roblox. A session changes settings only
  while the game runs. Shows real Valorant FPS from the game's own logs, and the frame times of a running game.
- **Processor and memory, Graphics:** what your hardware and power plan are really set to, which programs use the most,
  the page file, and a guide to undervolting. RemedyOs itself never changes clocks or voltages.
- **Storage:** drive health, what fills a folder, and cleaning up your own temporary files.
- **Network:** delay, jitter, lost packets, and DNS. It does not promise a lower ping.
- **Apps, Startup and services:** removes apps and switches things off, one by one. It protects what Windows, security
  and other apps need.
- **Privacy:** 12 settings that Microsoft documents.
- **Benchmark:** compares this PC with itself before and after a change, and says so when the difference is only noise.
- **Recovery:** original values are saved before the first change and are never overwritten. Restore one thing or all,
  take snapshots, make restore points, export and import recovery files, repair a damaged record, or take over a Valorant
  Optimizer backup. The [recovery guide](docs/RECOVERY.md) also covers a PC that no longer starts.
- **Registry:** a careful editor with undo, hidden until you switch on advanced mode.

| You see every change first | Each tweak can be undone |
| --- | --- |
| ![The review dialog](docs/images/review.png) | ![An applied tweak](docs/images/optimize.png) |

![A changed service, next to a protected one](docs/images/services.png)

The pictures show the sandbox mode, which changes nothing in Windows.

## What it never does

It does not touch Defender, the firewall, Windows Update, Secure Boot, TPM, Memory Integrity or Vanguard. The code
enforces this: it refuses to write to those registry areas, even if a tweak asked for it. It does not read or change a
game's memory, change a game's files, install or change drivers, overclock, or change voltages. It has no account, ads,
tracking or background service, and it works offline. It uses the network only when you start a connection test or look
for a new version.

## Install

RemedyOs is in alpha: [3.0.0-alpha.1](https://github.com/LilSmurffy/valorant-optimizer/releases/tag/v3.0.0-alpha.1) is the
first pre-release. All versions are under [Releases](https://github.com/LilSmurffy/valorant-optimizer/releases). GitHub marks
Valorant Optimizer 2.1.0 as "Latest" there until RemedyOs has a final version. You can also
[build it yourself](docs/BUILDING.md). Each version has these files:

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

**Coming from Valorant Optimizer?** Your saved originals are taken over before the first change, and the old backup is
left as it is. See [docs/MIGRATION.md](docs/MIGRATION.md). The last PowerShell version is in [legacy](legacy/README.md).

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
.\remedyos-cli.exe list Services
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

Measured with [tests/ui/Measure-App.ps1](tests/ui/Measure-App.ps1) on the packaged build of 3.0.0-alpha.1. PC: Core
i7-13620H, 16 GB, Windows 11 26H2, on 26 December 2026. No game was running, and the window was on an invisible desktop.
With a busy PC, it took up to 1.2 s until the window was there, and 0.34 % CPU.

| | Result | Goal |
| --- | --- | --- |
| Window is there | 0.5 s (median of 5 starts) | |
| Live readings show | 1.4 s (median of 5 starts) | |
| CPU, dashboard open | 0.08 % | under 1 % |
| CPU, minimized | 0.02 % | under 1 % |
| Memory of its own, as in Task Manager | 68 MB | under 150 MB |
| Memory including shared Windows files | 187 to 196 MB | |

## Do the tweaks make games faster?

Honestly: it depends on the PC, and there is little proof. Two of the CPU tweaks together gave 5 to 16 % more in a
*synthetic* test on one laptop. On the same laptop, comparing the whole old Valorant Optimizer power plan with Balanced
showed only 2 %, which is less than two runs of the same plan differ. No gain in a real game has been measured. Each
tweak shows its own evidence, and the app never promises a number. To test it yourself, play the same game
mode before and after, and compare the FPS table.

## More

[User guide](docs/GUIDE.md) · [All tweaks](docs/TWEAKS.md) · [Undo and recover](docs/RECOVERY.md) ·
[Build and release](docs/BUILDING.md) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md) ·
[Changelog](CHANGELOG.md) · [Licence: MIT](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md)

RemedyOs is not affiliated with Microsoft, Riot Games or any other company named here.
