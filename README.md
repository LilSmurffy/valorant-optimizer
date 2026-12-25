# Valorant Optimizer

Works on Windows 10 and 11, laptop or desktop. It detects the PC, applies only the
tweaks that fit it, checks that they stuck, and can undo everything.

It never touches Valorant's files, Vanguard, Secure Boot, TPM or drivers.

## Use it on any PC

1. Copy the ZIP to the PC and extract it.
2. Double-click `Start.cmd` and allow administrator rights.
3. Choose **1** to check the PC, then **2** to apply the recommended tweaks.
4. Restart Windows once.

The original settings are saved inside Windows on each PC. You can move or delete the
folder, but keep a copy so you can run Undo.

## Options without the menu

Run these in PowerShell, in this folder:

```powershell
.\Start.cmd -Action Check
```

```powershell
.\Start.cmd -Action Apply -Yes
```

```powershell
.\Start.cmd -Action Apply -Only cpu-idle,game-first
```

```powershell
.\Start.cmd -Action Undo -Yes
```

| Option | What it does |
| --- | --- |
| `-Action Check` | Shows the PC, the tweaks and advice. Changes nothing |
| `-Action Apply` | Applies the recommended tweaks |
| `-Action Undo` | Puts every original setting back |
| `-Action Fps` | Shows your real FPS from Valorant's own logs |
| `-Action Test` | Compares the old and new power plan in about 35 seconds |
| `-Only a,b` | Applies only these tweaks. Others from an earlier run are put back |
| `-Yes` | Skips the Y/N question |

## Tweaks

| Id | Used on | Evidence |
| --- | --- | --- |
| `cpu-idle` | Laptops (optional on desktops) | 5-16% higher average in 4 of 4 synthetic tests on a G6 KF, tested together with `p-cores-awake` |
| `p-cores-awake` | Intel laptops with P-cores and E-cores (optional on such desktops) | No clear gain alone |
| `pcie-full-speed` | All PCs | Not measured, same as Windows' High performance plan |
| `game-first` | All PCs, only if set to favor background services | Documented by Microsoft, not measured |
| `use-fast-gpu` | PCs with two graphics chips | Makes sure Valorant does not use the slow one |
| `no-background-recording` | All PCs, only if it was on | Recording uses performance |
| `game-mode` | All PCs, only if it was off | Windows default |

AMD CPUs keep their own core parking, because some Ryzen X3D chips need it for games.

Power tweaks go into a new plan called "Valorant Optimizer", copied from the plan the
PC was using. They only work while plugged in.

## What to expect

Tested on one real PC (GIGABYTE G6 KF) and on made-up PC profiles for the rules. Results on
other PCs will differ. A PC that is already set up well may gain nothing.

These usually matter more than any tweak, and **Check** points out most of them:

- The screen runs below its highest refresh rate
- The laptop is hot, on battery, or not in its performance mode
- Only one memory stick, or XMP/EXPO is off
- The monitor is plugged into the motherboard instead of the graphics card
- A browser or recorder is running during the game

In Valorant: Multithreaded Rendering on, Reflex On + Boost, VSync off, and a Max FPS
you can hold.

## Make a new version

1. Edit `tweaks.json`. Raise `version`, then add or change one tweak.
   - `recommendedFor`: `any`, `laptop` or `desktop`. Leave it empty for optional.
   - `needs`: `intelHybrid`, `twoGpus`, `valorant`, or nothing.
2. Run the tests:

```powershell
powershell -ExecutionPolicy Bypass -File .\tests\Run-Tests.ps1
```

3. Apply it, play the same game mode, and compare with `-Action Fps`.
4. Write the result in `CHANGELOG.md`, then save it in Git:

```powershell
git add -A
```

```powershell
git commit -m "Version 2.1.0: what you changed"
```

```powershell
git tag v2.1.0
```

5. Make the ZIP for other PCs:

```powershell
git archive --format=zip --prefix=Valorant-Optimizer/ -o ..\Valorant-Optimizer-2.1.0.zip v2.1.0
```

## Sources

- [Riot: micro-freezing or stuttering](https://support.riotgames.com/en-us/valorant/performance/micro-freezing-or-stuttering-in-valorant)
- [Microsoft: Win32PrioritySeparation values](https://learn.microsoft.com/en-us/archive/blogs/embedded/master-your-quantum)
- [NVIDIA: Valorant and Reflex](https://www.nvidia.com/en-us/geforce/campaigns/frames-win-games/valorant/)
- [Blur Busters: G-SYNC settings](https://www.blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/14/)
