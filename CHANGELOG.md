# Changelog

## 1.0.0 - 2026-12-25

- New power plan "Valorant G6KF": minimum CPU state 5%, P-core parking off, PCIe power saving off
- Processor scheduling set to Programs (it was on Background services)
- Added Undo.ps1, the FPS report and the frame-pacing test

Tried and removed:

- E-core parking off: Windows keeps this value at 4% in every plan on this PC

FPS before this version (Valorant's own logs): 273 average on 24 December, 76% of frames at 240 or faster.
FPS after: fill in after a few matches.
