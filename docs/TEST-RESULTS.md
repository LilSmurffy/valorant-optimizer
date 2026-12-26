# Test results

What was really run for 4.0.0-alpha.1, and what was not. All on 26 and 27 December 2026.

## How far each thing was tested

| Level | Meaning | What |
| --- | --- | --- |
| **Unit tested** | Rules and calculations, with made-up PCs | All of the engine, detection rules, recovery, comparisons |
| **Sandbox tested** | The real app on a real PC, changes only in memory | Every page, and applying and restoring all tweaks that fit that PC |
| **Virtual machine tested** | Real changes on a PC that is thrown away | The installer, on new virtual PCs of GitHub. **No tweak and no other change of version 4 yet** |
| **Physical hardware tested** | Real changes on a real PC | Seven changes with 3.0.0-alpha.1, see [the roadmap](../ROADMAP.md#tried-for-real). **None with version 4** |
| **Untested** | | See the end of this page |

The PC: GIGABYTE G6 KF laptop, Core i7-13620H (6 fast and 4 efficient cores), RTX 4060 and Intel UHD graphics, 16 GB, Windows 11 Pro
26H2, build 26300 (Insider), x64.

## Automatic tests

| Test | Result |
| --- | --- |
| Unit tests | 764 of 764 passed. Repeated 299 times on eight virtual PCs of GitHub, none failed |
| Starting and closing again and again | 1,318 times on five virtual PCs of GitHub. It always ended at once |
| Window tests, 35 parts | All passed on the final x64 package. 34 parts with 171 steps in two halves, then the part that runs all eight benchmarks |
| Frame times against a program with a known pace | Passed: 94.1 FPS measured, 94.5 real |
| Installers for x64 and ARM64, read and unpacked, not installed | Passed: every file is the same as in the portable version, one shortcut, nothing else |
| Installers for x64 and ARM64 on new virtual PCs of GitHub | Passed: install, basic window tests of the installed app in the sandbox, repair, remove. Saved originals and preferences stayed |
| Checksums of the packages | Passed |
| Links between documents | 85 of 85 are fine |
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
| Other display scales | Every page at 960 × 540, the room that 200 % leaves on a full-HD screen: no button or field lies outside of the window, and pictures were looked at. The scale of the real screen was not changed |
| Update of an installed version 3 | **Not run for version 4.** It passed for 3.0.0-alpha.1 with an installer of a higher number |

## One crash without an explanation

On 26 December the app crashed once in a window test, about four seconds after its start, while the Gaming Center opened for the first
time. Windows recorded an access violation below WinUI's layout. There is no memory dump of it, so the cause is **not known**.

It did not come back in 274 fresh starts that open the same page, in more than 3,000 automatic page changes with memory cleaned up at
random moments, or in the final round. The test PC also runs a tool that loads its own code into every program, RemedyOs included.
Whether that had a part in it is not known either. The window tests now keep a memory dump of every crash.

The search did find other things, and these are fixed:

| Found | How often | After the fix |
| --- | --- | --- |
| The app crashed inside WinUI, or hung, while its window closed | 7 of 277 starts under artificial load | Not seen again in 644 starts, but see below |
| The program did not end after its window was closed, and stayed in memory until the user signs out. The first try to build this release on GitHub stopped with this symptom | Rarely. In 8 of 13 starts when .NET was made to clean up at that moment | None in 16 under the same condition, and none in 1,318 ordinary ones |
| The startup list needed 17 seconds while a game was running, because .NET opened the memory of other programs to learn their file | Always | 0.6 seconds, and no access to memory |
| What was ticked in a list got lost when the list was read again | 4 of 5 | None in 6 runs. A seventh stopped at a mistake in the test, most likely because it looked for the list too early |
| Power Management showed the values of the old plan under the name of a new copy | 2 of 9 | None in 10 |
| A file could not be saved while another program had it open | Once in a unit test | Tried again for a second, with tests |

The first round after the fix for closing had 201 counted starts in three copies. One start ended with exit code 1, without a crash entry
in Windows' log. A fourth copy failed its step, and its output was not kept, so its starts are not counted. The 443 starts after that had
no problem. Neither of the two is explained.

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
