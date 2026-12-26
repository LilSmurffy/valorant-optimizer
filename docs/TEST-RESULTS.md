# Test results

What was really run for 4.0.0-alpha.1, and what was not. All on 26 December 2026.

## How far each thing was tested

| Level | Meaning | What |
| --- | --- | --- |
| **Unit tested** | Rules and calculations, with made-up PCs | All of the engine, detection rules, recovery, comparisons |
| **Sandbox tested** | The real app on a real PC, changes only in memory | Every page, and applying and restoring all tweaks that fit that PC |
| **Virtual machine tested** | Real changes on a PC that is thrown away | **Nothing of version 4 yet.** GitHub's virtual PCs ran the installer and basic window tests of 3.0.0-alpha.1 |
| **Physical hardware tested** | Real changes on a real PC | Seven changes with 3.0.0-alpha.1, see [the roadmap](../ROADMAP.md#tried-for-real). **None with version 4** |
| **Untested** | | See the end of this page |

The PC: GIGABYTE G6 KF laptop, Core i7-13620H (6 fast and 4 efficient cores), RTX 4060 and Intel UHD graphics, 16 GB, Windows 11 Pro
26H2, build 26300 (Insider), x64.

## Automatic tests

| Test | Result |
| --- | --- |
| Unit tests | 760 of 760 passed |
| Window tests, 33 parts | @@WINDOW@@ |
| Frame times against a program with a known pace | Passed: 94.1 FPS measured, 94.5 real |
| Installer, read and unpacked, not installed | @@MSI@@ |
| Checksums of the packages | Passed |
| Links between documents | @@DOCS@@ |
| Build with all warnings as errors | x64 and ARM64 passed |

The window tests start the packaged app on an invisible desktop, press its buttons through the interface that screen readers
use, and compare Windows' settings before and after. Every part ended with "Windows is exactly as it was".

## Asked for in the project brief

| | Tested |
| --- | --- |
| Hardware or Windows builds that do not fit | Unit tests with made-up AMD, Intel, ARM64, desktop, laptop and low-memory PCs |
| Missing, empty and unusual values | Unit tests |
| Conflicts and dependencies between tweaks | Unit tests |
| A change that is interrupted, and the way back | Unit tests, and a game session that was left open in the sandbox |
| Damaged, deleted and newer records of originals | Unit tests, and the page in the sandbox |
| Broken or hostile profiles, recovery files and snapshots | Unit tests |
| No administrator rights, or "No" at the prompt | Unit tests only. User Account Control is off on the test PC |
| Records of version 3 | Unit tests. The command `check` also read the 7 originals that 3.0.0-alpha.1 had saved on the test PC, without a problem |
| Backups of Valorant Optimizer | Unit tests, and an import in the sandbox |
| Keyboard, names for screen readers | Window tests. Not tried by ear |
| Light and dark theme, reduced motion | Window tests and pictures |
| Other display scales | @@DPI@@ |
| Update of an installed version 3 | **Not run for version 4.** It passed for 3.0.0-alpha.1 with an installer of a higher number |

## Not tested

- **Any real change to Windows with version 4.** That needs a test PC or the owner's approval
- Power Management for real: making, changing and deleting plans, and settings that need a restart
- Corrections of the Bad Tweak Detector for real, above all the boot options
- Removing apps and Windows features, "Restore everything", and going back to a snapshot, for real
- Measuring a real game, and games with DirectX 9, DirectX 12 or Vulkan
- The administrator prompt of Windows
- Windows 10, AMD processors and graphics, Intel Arc, desktop PCs, and a real ARM64 PC
- The list of what slowed down a start of Windows, with real entries: the test PC has none. The reader was tested with made-up ones
- Buttons that open parts of Windows
