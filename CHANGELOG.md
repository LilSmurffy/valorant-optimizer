# Changelog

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
