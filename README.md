# Valorant optimizer for the GIGABYTE G6 KF

Made for: i7-13620H, RTX 4060 Laptop, 16 GB RAM, MSI MAG 276CXF (1080p, 280 Hz).

## What limits your FPS

Heat, not graphics settings. Measured on 25 December 2026:

| Check | Result |
| --- | --- |
| Average FPS in the last four sessions (Valorant's own logs) | 216, 209, 287, 273 |
| Frames at 240 FPS or faster in the latest session | 76% |
| CPU temperature with 8 busy threads | about 92 °C, and Windows reports the CPU as limited |
| In-game graphics | already at the lowest settings |
| Monitor | already at 280 Hz, connected to the RTX 4060 |

A locked 280 FPS in every fight is not realistic for this CPU. Averaging near 280
with fewer drops is a fair goal, and cooling is what gets you there.

## Do these yourself (biggest gain first)

1. **Cooling.** Lift the back of the laptop, clean the fans and vents, and plug in
   the original charger. If it still passes 90 °C, have the thermal paste replaced.
2. **Performance mode and maximum fans.** The fan control app is not installed on
   this PC. Get "Control Center" from the G6 KF support page on gigabyte.com.
   Do not use "Control Center S" from the Microsoft Store: that one is from Acer.
3. **Close Brave before playing.** It was using about 8% of the CPU while idle.
4. **In Valorant, Settings > Video:**
   - Display mode: Fullscreen
   - Multithreaded Rendering: On
   - NVIDIA Reflex Low Latency: On + Boost
   - VSync: Off
   - Max FPS Always: On, **240**. Raise it to 277 once the CPU stays under 85 °C.
5. **Adaptive-Sync.** Turn it on in the monitor menu, then in NVIDIA Control Panel >
   Set up G-SYNC. The monitor supports 48-280 Hz, so small FPS dips look smooth.

## Use the scripts

Open PowerShell as administrator in this folder.

Apply the tweaks:

```powershell
powershell -ExecutionPolicy Bypass -File .\Optimize.ps1
```

Put everything back:

```powershell
powershell -ExecutionPolicy Bypass -File .\Undo.ps1
```

See your real FPS after playing:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\Get-ValorantFps.ps1
```

## What the scripts change

| Tweak | Before | After | Evidence |
| --- | --- | --- | --- |
| Minimum CPU state | 100% | 5% | Higher average in all three tests, see below |
| P-core parking | Allowed | Off | No clear gain alone, kept because the tested combination won |
| PCIe power saving | Maximum | Off | Not measured, same as Windows' High performance plan |
| Processor scheduling | Background services | Programs | Not measured, Microsoft documents it as favoring the app in front |

The first three live in a new power plan called "Valorant G6KF". Your old plans are
not edited.

The CPU state result comes from `tools\Test-FramePacing.ps1`, a synthetic test. The
new settings averaged 8%, 16% and 5% more frames than the old plan in three tests. The
slowest frames (1% lows) did not improve every time. The test is noisy and is not
Valorant, so trust `Get-ValorantFps.ps1` after a few real matches.

## Make a new version

1. Edit `tweaks.json`: change a value, or add a line. Raise `version`.
2. Change one thing at a time, then run `Optimize.ps1`. It keeps your saved originals.
3. Play the same game mode and compare with `Get-ValorantFps.ps1`.
4. Write the result in `CHANGELOG.md`. Remove the tweak if it did not help.
5. Save the version in Git (change the number and the message):

```powershell
git add -A
```

```powershell
git commit -m "Version 1.1.0: what you changed"
```

```powershell
git tag v1.1.0
```

`git log --oneline` lists your versions. `git checkout v1.0.0 -- tweaks.json` brings
back the tweaks from version 1.0.0.

If you remove a tweak from `tweaks.json`, run `Undo.ps1` first, then `Optimize.ps1`.

## Left out on purpose

- Anything that edits Valorant's files, Vanguard, Secure Boot or TPM (ban or launch risk)
- Turning off more Windows security for FPS
- Overclocking and extra voltage: this laptop is already too hot
- "Network" and "input lag" registry packs: no evidence they help

## Sources

- [Riot: micro-freezing or stuttering](https://support.riotgames.com/en-us/valorant/performance/micro-freezing-or-stuttering-in-valorant)
- [Microsoft: Win32PrioritySeparation values](https://learn.microsoft.com/en-us/archive/blogs/embedded/master-your-quantum)
- [NVIDIA: Valorant and Reflex](https://www.nvidia.com/en-us/geforce/campaigns/frames-win-games/valorant/)
- [Blur Busters: G-SYNC settings](https://www.blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/14/)
- [MSI: MAG 276CXF datasheet](https://storage-asset.msi.com/datasheet/monitor/us/MAG-276CXF.pdf)
- [Riot: Vanguard security update](https://www.riotgames.com/en/news/vanguard-security-update-motherboard)
