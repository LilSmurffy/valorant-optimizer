# Test results

What was really run for 4.0.0, and what was not. All on 27 and 28 December 2026.

## How far each thing was tested

| Level | Meaning | What |
| --- | --- | --- |
| **Unit tested** | Rules and calculations, with made-up PCs | All of the engine, detection rules, recovery, comparisons, the app list and its queue |
| **Sandbox tested** | The real app, changes only in memory | Every page, on three PCs: the laptop below and two virtual ones. Applying and restoring the tweaks that fit them |
| **Virtual machine tested** | Real changes on a PC that is thrown away afterwards | Tweaks, apps, repair of Windows, installer, updates from older versions, Smart App Control: [see below](#real-changes-on-throwaway-pcs) |
| **Physical hardware tested** | Real changes on a real PC | Seven changes and the installer with 3.0.0-alpha.1, see [the roadmap](../ROADMAP.md#tried-for-real). **None with version 4** |
| **Untested** | | See the end of this page |

| PC | Used for |
| --- | --- |
| GIGABYTE G6 KF laptop: Core i7-13620H (6 fast and 4 efficient cores), RTX 4060 and Intel UHD graphics, 16 GB, Windows 11 Pro 26H2, build 26300 (Insider), x64 | Unit and sandbox tests, speed. Nothing was changed on it, installed or removed |
| Virtual PC of GitHub `windows-latest`: AMD EPYC, no graphics card, no battery, Windows Server 2025, build 26100, x64 | Real changes and sandbox tests |
| Virtual PC of GitHub `windows-11-arm`: no graphics card, no battery, Windows 11 Enterprise 25H2, build 26200, ARM64 | Real changes and sandbox tests |

## Automatic tests

| Test | Command | Result |
| --- | --- | --- |
| Build with all warnings as errors | `dotnet build RemedyOs.slnx -c Release` | No warning and no error, x64 and ARM64 |
| Unit tests | `dotnet test --project tests/RemedyOs.Tests -c Release` | 1,001 tests: 1,000 passed, none failed, 1 skipped, because Windows refuses its efficiency mode on the laptop |
| Window tests on the laptop, whole suite | `.\tests\ui\Run-Tests.ps1` | 226 of 226 steps in 45 parts, on the packaged release build, 15 minutes |
| Window tests on the virtual PCs, whole suite | the same, in [real.yml](../.github/workflows/real.yml) | 226 of 226 steps on each of the two PCs in the first complete round. In later rounds up to 4 steps failed on a PC, each time because of the tests. They pressed a button twice before a dialog had opened, or gave up when Windows did not find a button at once, although the picture of that moment shows it. They ask again now, and the report lists what was found late: on x64 it was 15 to 17 milliseconds for the controls that had failed before. While this was corrected, one step wrongly asked for a menu entry that only PCs with two graphics chips have. The newest round is in the checks of the release's pull request |
| Tests of Valorant Optimizer | `.\legacy\tests\Run-Tests.ps1` | All passed |
| Installers for x64 and ARM64, read and unpacked, not installed | `.\tests\Test-Installer.ps1 -Msi <file>` | Passed: every file is the same as in the portable version, one shortcut, nothing else |
| Signatures inside the packages | `.\build\Test-Signatures.ps1` | 250 files of other makers still have their signature. The 15 files of RemedyOS, installer included, have **none** |
| Links between documents | `.\tests\Test-Docs.ps1` | All fine |

The window tests start the packaged app, press its buttons through the interface that screen readers use, and compare Windows' settings
before and after. On the laptop every part ended with "Windows is exactly as it was", and three steps had nothing to choose, because the laptop has
those settings already: the report says so at these steps. One correction came after that run: an installation that is
interrupted because Windows closes its package manager is no longer started a second time. It has unit tests, and the tests with real apps
ran again with it.

## Real changes on throwaway PCs

GitHub gives every run new virtual PCs and deletes them afterwards. [real.yml](../.github/workflows/real.yml) runs the scripts in
[tests/vm](../tests/vm) there. They read the results from Windows itself, not from what RemedyOS says about them.

| Test | Windows Server 2025, x64 | Windows 11, ARM64 |
| --- | --- | --- |
| Tweaks applied, every value read back and compared with the catalog, then restored and compared with before | 58 of 71 tweaks, 82 values: all right | 60 of 71 tweaks, 84 values: all right |
| Tweaks that the PC had already: their values were set to something else first, so that there was something to change | 10 | 9 |
| The user's own power plan stays as it was, while tweaks are applied and afterwards | Passed | Passed |
| One of two tweaks is restored alone | Passed | Passed |
| RemedyOS is ended in the middle of a change, and the originals still come back | Passed, 4 times | Passed, 4 times |
| App installed and removed as the first app of a new account | jq | jq |
| Older version replaced by the newest one | 7-Zip, Notepad++, jq | 7-Zip, Notepad++, jq |
| Two apps in one go, a list written and read again, both removed | 7-Zip and Notepad++ | 7-Zip and Notepad++ |
| An app that does not exist | Fails with the reason, nothing else happens | The same |
| All 289 apps of the list exist in the catalog of Windows Package Manager | 289 of 289, also with the old Windows Package Manager 1.11 that comes with this PC | 289 of 289 |
| Windows checks and repairs itself (DISM CheckHealth and ScanHealth, SFC) | Passed. SFC replaced files, and RemedyOS said so | Not run |
| New installation, start, repair, removal. Saved originals and preferences stay | Passed, in the [build](../.github/workflows/build.yml) | Passed, in the build |
| Portable version unpacked and started | Passed | Passed |
| Update from 4.0.0-alpha.1, with a tweak applied by the old version and restored by the new one | Passed | Not run |
| Update from 3.0.0-alpha.1, the same way | Passed | Not run |
| Valorant Optimizer 2.1.0, with its saved originals taken over, and without | Passed | Not run |
| Smart App Control on | Not run | Windows blocks the unsigned program, as expected. The installer stops before that with an explanation |

**Tweaks that were never applied for real,** because these PCs do not have what they need: Keep the fast P-cores awake (needs an Intel processor with two kinds of cores), the 7 tweaks for battery use, Turn on hardware-accelerated GPU scheduling, and Run on the fast graphics card, which was tried once with version 3.
Unit tests apply and restore each of them on a simulated Windows.

Not everything above is an ordinary PC. Windows Server is not Windows 11, and a virtual PC has no real graphics card, no battery and no
firmware settings of its own. The accounts there have administrator rights, so the question for them was never shown.

## One crash without an explanation

On 26 December the app crashed once in a window test, about four seconds after its start, while the Gaming Center opened for the first
time. Windows recorded an access violation below WinUI's layout. There is no memory dump of it, so the cause is **not known**.

It did not come back in 274 fresh starts that open the same page, in more than 3,000 automatic page changes with memory cleaned up at
random moments, or in the final round. The test PC also runs a tool that loads its own code into every program, RemedyOS included.
Whether that had a part in it is not known either. The window tests now keep a memory dump of every crash.

It has not come back in any test of 4.0.0 either, on three PCs.

The search did find other things, and these were fixed in 4.0.0-alpha.1:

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

- **Any real change with version 4 on a physical PC**
- The 10 tweaks named above, for real
- Power Management for real: making, changing and deleting plans by hand. The tweaks make their own copy of the plan, which was tested
- Corrections of the Bad Tweak Detector for real, above all the boot options
- Changing services, startup programs, scheduled tasks and Windows features with version 4, removing Store apps, and going back to a snapshot, for real
- DISM RestoreHealth for real
- Measuring a real game, and games with DirectX 9, DirectX 12 or Vulkan. No game was started, Valorant and Path of Exile included
- The administrator prompt of Windows, and what happens after "No", apart from unit tests
- Windows 10, Windows 11 on an ordinary x64 PC other than the laptop, AMD Ryzen processors, AMD graphics, Intel Arc, desktop PCs, and a real
  ARM64 PC
- A screen reader by ear. The window tests check that every control has a name
- The list of what slowed down a start of Windows, with real entries. The reader was tested with made-up ones
- A signed package. There is no certificate yet, so the signing part of the release workflow has never run

One limit is known: on an account that has never installed a program, Windows Package Manager can keep an old list for up to a minute and a
half after the first installation. RemedyOS therefore asks Windows itself whether an app is gone, and says "not confirmed" instead of guessing.
