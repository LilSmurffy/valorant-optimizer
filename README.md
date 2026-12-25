<img src="assets/WinPulse-256.png" width="96" alt="">

# WinPulse

**Performance. Precision. Control.**

An open-source, hardware-aware Windows performance, privacy, and optimization suite. It looks at your PC, shows what
Windows is really set to, changes only what you approve, checks every change, and can undo each one.

> **Alpha.** This is the first working milestone of the successor to Valorant Optimizer. Several planned modules are
> not built yet. The [roadmap](ROADMAP.md) lists what works, what does not, and what was not tested.

![Dashboard with live readings](docs/images/dashboard.png)

## What it does

- **Dashboard:** live processor, graphics, memory, storage, network and battery readings. If Windows does not provide
  a value, it says "not available".
- **Optimize:** eight tweaks in the profiles Balanced, Gaming, Aggressive and Custom. Each one shows its risk, the
  evidence for it, and a link to the vendor's documentation.
- **Games:** finds Riot, Steam, Epic Games and Roblox games, lets known games use the fast graphics card, and shows
  your real Valorant FPS from the game's own logs.
- **Benchmark:** a synthetic CPU frame-pacing test, and a fair comparison of two power plans.
- **Recovery:** original values are saved before the first change and are never overwritten. Restore one tweak or all,
  export recovery files, or take over a Valorant Optimizer backup.

| You see every change first | Each tweak can be undone |
| --- | --- |
| ![The review dialog](docs/images/review.png) | ![An applied tweak](docs/images/optimize.png) |

The pictures show the sandbox mode, which changes nothing in Windows.

## What it never does

It does not touch Defender, the firewall, Windows Update, Secure Boot, TPM, Memory Integrity or Vanguard. The code
enforces this: it refuses to write to those registry areas, even if a tweak asked for it. It does not read or change a
game's memory, change a game's files, install or change drivers, overclock, or change voltages. It has no account, ads, tracking or background service, and it
works offline.

## Install

There is no WinPulse release yet. For now, [build it yourself](docs/BUILDING.md). Once there is one:

1. Download the portable ZIP and `SHA256SUMS.txt` from
   [Releases](https://github.com/LilSmurffy/valorant-optimizer/releases).
2. Compare the checksum with the line in `SHA256SUMS.txt`:

   ```powershell
   Get-FileHash .\WinPulse-*-portable.zip
   ```

3. Extract it and start `WinPulse.exe`. .NET is included.

Start it normally, not as administrator. It asks for administrator rights only for a change that needs them.

**Coming from Valorant Optimizer?** Your saved originals are taken over before the first change, and the old backup is
left as it is. See [docs/MIGRATION.md](docs/MIGRATION.md). The last PowerShell version is in [legacy](legacy/README.md).

## Try it without changing anything

```powershell
.\WinPulse.exe --sandbox
```

Everything works, but changes happen in memory only. The command line tool can do the same:

```powershell
.\winpulse-cli.exe status
.\winpulse-cli.exe plan --profile Gaming
.\winpulse-cli.exe apply --profile Gaming --sandbox --yes
.\winpulse-cli.exe restore
```

`.\winpulse-cli.exe --help` lists all commands. Add `--json` for output a script can read.

## Compatibility

| | State |
| --- | --- |
| Windows 11, x64 | Developed and tested on one laptop |
| Windows 10 version 2004 or newer, x64 | Should work, not tested |
| ARM64 | Builds, never started |

## How fast is WinPulse itself?

Measured with [tests/ui/Measure-App.ps1](tests/ui/Measure-App.ps1) on the packaged build of 3.0.0-alpha.1. PC: Core
i7-13620H, 16 GB, Windows 11 26H2.

| | Result | Goal |
| --- | --- | --- |
| Window is there | 0.5 s (median of 5 starts) | |
| Live readings show | 1.4 s (median of 5 starts) | |
| CPU, dashboard open | 0.1 to 0.2 % | under 1 % |
| CPU, minimized | 0.01 to 0.03 % | under 1 % |
| Memory of its own, as in Task Manager | 65 to 68 MB | under 150 MB |
| Memory including shared Windows files | 184 to 187 MB | |

## Do the tweaks make games faster?

Honestly: it depends on the PC, and there is little proof. Two of the CPU tweaks together gave 5 to 16 % more in a
*synthetic* test on one laptop. No gain in a real game has been measured. Each tweak shows its own evidence, and the
app never promises a number. To test it yourself, play the same game mode before and after, and compare the FPS table.

## More

[Build and release](docs/BUILDING.md) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md) ·
[Changelog](CHANGELOG.md) · [Licence: MIT](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md)

WinPulse is not affiliated with Microsoft, Riot Games or any other company named here.
