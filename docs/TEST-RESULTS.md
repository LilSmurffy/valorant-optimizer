# Test results

What was really run, and what was not. The first part is about what is new in 4.1.0-alpha.2. Everything after it is about 4.1.0-alpha.1 on 28 December 2026, unless it says something else. [The results of 4.0.0](#version-400) are further down.

## Version 4.1.0-alpha.2: updates, drivers, installer files and the new look

29 December 2026, on the laptop below and in the sandbox. **Nothing was installed, updated or removed on it, and no driver was changed.** Real updates, the mouse and the display scales were tested on
[virtual PCs of GitHub](https://github.com/LilSmurffy/valorant-optimizer/actions/runs/52565606933) that are thrown away afterwards.

| What | How it was tested | Not tested |
| --- | --- | --- |
| **Updates, portable version** | Real program folders of 4.1.0-alpha.1 and a newer build, exchanged by the real helper: forward, back, with a damaged new version, with a file that another program holds, and with a wrong checksum. Compared file by file afterwards. Each time either the new version was complete or the old one was back, and a file of the user stayed | The step from the button to the helper, because no published version has it yet |
| **Updates, installed version** | Unit tests with a made-up Windows Installer, and [the real one](../tests/vm/Test-Upgrade.ps1) on Windows Server 2025. A new version was installed. One that does not start was replaced by the one from before. Going back to 4.1.0-alpha.1 kept the originals. A file changed after the approval was refused, and so was a version that another program had registered for the account alone. Nothing was left over | The step from the button to the helper. Windows 11, and ARM64 |
| **Search for a new version** | The real list on GitHub, and made-up ones | |
| **Installer files** | Kinds recognized in made-up files and in real programs of Windows, a file that changes after the approval, the page in the sandbox | A real installation without a window |
| **Search for drivers** | The real servers of NVIDIA and Intel, with the RTX 4060, the Intel graphics and the Intel Wi-Fi card of the laptop. It found exactly the versions that are installed | Other chips. Windows Update, which a policy forbids to offer drivers on this laptop |
| **Loading a driver** | The real package of Intel for the Wi-Fi card, 66 MB: loaded, its signature checked, and refused after one byte was changed. It was not started | The packages for graphics, which are up to 1 GB |
| **Installing drivers, and going back** | Unit tests and the sandbox with invented devices: several at once, stopped, refused, waiting for a restart, and back | **Every real installation, and the real way back.** The laptop is used every day, and the virtual PCs have no such devices |
| **Look and font** | All pages in dark, the main ones in light, 1366×768, and the room that 200 % scale leaves. Contrast is calculated. On three virtual PCs with a real scale of 100, 125, 150 and 175 %, larger text, high contrast and without animations | A real scale of 200 % |
| **Movement and sounds** | That they can be switched off, and that the sounds are short, soft and end without a click. With the input of a mouse on three virtual PCs: a button lifts, gives way and works, and so do the menu and a switch. A dialog on Windows 11 only | Nobody has listened to the sounds yet |

| Test | Result |
| --- | --- |
| Unit tests | 1,473 tests, all passed |
| Window tests on the laptop | 299 steps in 60 parts, all passed, 21 minutes. A few widths and one jump on a page were corrected after that. The 11 parts that touch those pages ran again and passed, two of them in light as well, and the guided way in light |
| All checks of the pull request on the virtual PCs, Windows 11 ARM64 and Windows Server 2025 and 2022 | 32 checks, all passed. Among them the window tests on all three, and 28 steps with real installations and updates |
| Without the file of the font | Another font of Windows steps in, and the guided way from Home to the review passed |
| Installers for x64 and ARM64, read and unpacked, not installed | Passed: every file is the same as in the portable version |

What these tests and the pictures found, corrected since: the installer could not be built with the font in it, "See what is new" opened the settings at the top and not at the new version,
the advanced list cut off values, and text ran into the lines of a chart.

A look at the code for security found gaps that a harmful program on the same PC could have used: when old folders of an update are deleted, when a version is installed or removed, and
when a loaded driver package is exchanged on the disk. They are closed, but for [one short moment](ARCHITECTURE.md#administrator-rights).

## How far each thing was tested

| Level | Meaning | What |
| --- | --- | --- |
| **Unit tested** | Rules and calculations, with made-up PCs | All of the engine, the cleanup with 86 rules on six made-up releases of Windows, the approval, the journal, the choice of graphics drivers with invented chips and offers, recovery, the app list |
| **Sandbox tested** | The real app, changes only in memory | Every page, on four PCs: the laptop below and three virtual ones |
| **Virtual machine tested** | Real changes on a PC that is thrown away afterwards | Cleaning up and going back, removing an app and installing it again, tweaks, apps, repair of Windows, installer, updates from older versions, Smart App Control: [see below](#real-changes-on-throwaway-pcs) |
| **Physical hardware tested** | Real changes on a real PC | Seven changes and the installer with 3.0.0-alpha.1, see [the roadmap](../ROADMAP.md#tried-for-real). **None with version 4** |
| **Watched with people** | | **Nobody yet.** [The script is ready](USABILITY-TEST.md) |
| **Untested** | | [See below](#not-tested) |

| PC | Used for |
| --- | --- |
| GIGABYTE G6 KF laptop: Core i7-13620H (6 fast and 4 efficient cores), RTX 4060 and Intel UHD graphics, 16 GB, Windows 11 Pro 26H2, build 26300, x64 | Unit and sandbox tests, speed. Nothing was changed on it, installed or removed |
| Virtual PC of GitHub `windows-11-arm`: Windows 11 Enterprise 25H2, build 26200, ARM64, no graphics card, no battery | Real changes and sandbox tests |
| Virtual PC of GitHub `windows-2025`: AMD EPYC, Windows Server 2025, build 26100, x64, no graphics card, no battery | Real changes and sandbox tests |
| Virtual PC of GitHub `windows-2022`: Windows Server 2022, build 20348, x64, no graphics card, no battery | Real changes and sandbox tests |

Which releases of Windows that covers, and which not, is in [WINDOWS-COMPATIBILITY.md](WINDOWS-COMPATIBILITY.md). The two servers do not count as any of them.

## Automatic tests

| Test | Command | Result |
| --- | --- | --- |
| Build with all warnings as errors | `dotnet build RemedyOs.slnx -c Release` | No warning and no error, x64 and ARM64 |
| Unit tests | `dotnet test --project tests/RemedyOs.Tests -c Release` | 1,395 tests, all passed. Two for the manifest were added after the preview, and passed as well |
| Window tests on the laptop | `.\tests\ui\Run-Tests.ps1` | 286 steps in 58 parts, all passed, 17 minutes. The part that watches memory over 520 page changes was added after that, and passed as well |
| Window tests on the three virtual PCs | the same, in [real.yml](../.github/workflows/real.yml) | All passed: 286 steps on Windows 11, and 278 on each server, where nothing can be cleaned up. The newest run, with the part about memory, is in the checks of the pull request |
| All 289 apps of the list exist in the catalog of Windows Package Manager | [catalog.yml](../.github/workflows/catalog.yml) | All, on x64 and ARM64 |
| Tests of Valorant Optimizer | `.\legacy\tests\Run-Tests.ps1` | All passed |
| Installers for x64 and ARM64, read and unpacked, not installed | `.\tests\Test-Installer.ps1 -Msi <file>` | Passed: every file is the same as in the portable version, one shortcut, nothing else |
| Signatures inside the packages | `.\build\Test-Signatures.ps1` | 250 files of other makers still have their signature. The 15 files of RemedyOS, installer included, have **none** |
| Links between documents | `.\tests\Test-Docs.ps1` | All fine |

The window tests press the buttons of the real app through the interface that screen readers use, and compare Windows' settings before and after. On the laptop,
every part ended with "Windows is exactly as it was".

**What the new pages were tried with:** a new user who scans, keeps Game Pass and Bluetooth, unticks one suggestion, reviews, applies one change and undoes it. Nothing may
be written before the approval, and the test reads the settings to make sure. Also leaving and coming back, guided and advanced view, Cancel, own presets, files of others with
wrong or forbidden content, a cleanup that was cut off, a plan that no longer fits, and a graphics driver that is offered, approved, installed, waiting for a restart, or refused.
All of that in the sandbox, the drivers with invented chips and offers.

**How it looks,** on the three virtual PCs: 100, 125, 150 and 175 % scale, the room that 200 % leaves on a full-HD screen, 150 % text, light, dark and high contrast, without
animations, and 1366×768 and 1920×1080 dots. Nothing on the way from Home to the review sticks out of the window, and the buttons at the bottom stay visible. A real scale of 200 % was
not possible there, because the screens are too small for it. Real key presses went from Home over the scan to the review on all three.

## Real changes on throwaway PCs

GitHub gives every run new virtual PCs and deletes them afterwards. [real.yml](../.github/workflows/real.yml) runs the scripts in [tests/vm](../tests/vm) there. They read the
results from Windows itself, not from what RemedyOS says about them.

### Cleaning up

| Test | Windows 11 25H2, ARM64 | Windows Server 2025 and 2022, x64 |
| --- | --- | --- |
| A scan and a list only read. 844 states are compared: every service, task, app, feature and startup entry, and the values of the rules | Passed | Passed, 876 and 804 states |
| Without an approval, with one for another list, and after something changed meanwhile, nothing happens | Passed | Passed, 876 and 804 states |
| 24 lines are changed: 1 startup entry, 1 service, 1 task, 1 Windows feature and 20 settings. Windows then says the same, value by value | Passed, 41 states as listed and no other | Not possible: these are none of the six releases that the rules know, so nothing can be selected. That was tested |
| A second scan finds nothing of it again | Passed | |
| Everything goes back | Passed | |
| RemedyOS is ended in the middle, after 10, 14 and 15 values. The next start notices it, and everything goes back | Passed, 3 times | |
| Solitaire & Casual Games is uninstalled for the account, stays for new accounts, and is installed again | Passed | |
| A program that only calls itself Steam is left alone | Passed | |

**What Windows changes by itself is told apart by Windows' own logs.** Now and then Windows switches the start of the download service, two tasks of Work Folders and, on Server
2025, a task of the printer. RemedyOS is not involved: on a PC where it was never started, the printer task switched itself off as well, after about seven minutes. On Windows 11 ARM64, Windows installs the app Start Experiences by itself in the first minutes, with or without RemedyOS. A difference
without such an entry in the log counts as a fault.

### Everything else

| Test | Windows Server 2025, x64 | Windows Server 2022, x64 | Windows 11, ARM64 |
| --- | --- | --- | --- |
| Tweaks applied, every value read back and compared with the catalog, then restored and compared with before | 59 of 73 tweaks, 83 values: all right | 48 of 73 tweaks, 68 values: all right | 61 of 73 tweaks, 85 values: all right |
| One of two tweaks is restored alone, and the user's own power plan stays as it was | Passed | Passed | Passed |
| RemedyOS is ended in the middle of a change, and the originals still come back | Passed, 4 times | Passed, 4 times | Passed, 4 times |
| Apps installed, updated from an older version and removed: jq, 7-Zip, Notepad++. Two in one go, a list written and read again, and an app that does not exist | Passed | Not run | Passed |
| Windows checks and repairs itself (DISM CheckHealth and ScanHealth, SFC) | Passed | Not run | Not run |
| New installation, start, repair, removal. Saved originals and preferences stay | Passed, in the [build](../.github/workflows/build.yml) | Not run | Passed, in the [build](../.github/workflows/build.yml) |
| Update from 3.0.0-alpha.1, 4.0.0-alpha.1, 4.0.0 and 4.1.0-alpha.1, with tweaks applied by the old version and restored by the new one. The last one to the build after it, 4.1.0-dev | Passed | Not run | Not run |
| Valorant Optimizer 2.1.0, with its saved originals taken over, and without | Passed | Not run | Not run |
| Windows Update is asked for graphics drivers | It says that a policy turned updates off, and RemedyOS shows that | The same | The same |
| Smart App Control on | Not run | Not run | Windows blocks the unsigned program, as expected. The installer stops before that with an explanation |

## Found by these tests, and fixed

| Found | Where |
| --- | --- |
| On a Windows without rules, RemedyOS said "You're all set for this check". It now says that it has no suggestions for this Windows, and why | Servers |
| With PC health as the first page, it waited forever. The lists of services and apps could show an error there | Laptop |
| When the window came to the front without a click, the keyboard did nothing until somebody clicked | Look test on Windows 11 ARM64 |
| The four steps on top of the cleanup called themselves buttons also where they cannot be pressed, and "Check now" in the App Center had no name for screen readers | Laptop |
| The question before the start of a cleanup showed only the names of the changes. It now says what happens, and in the advanced view every value | Pictures |
| Without a mouse, only the first row of several lists could be reached, and only the first of the seven goals chosen. A test now walks through every page with Tab | Laptop |
| With Graphics drivers as the first page, RemedyOS did not start | Laptop |
| The columns of the advanced list did not line up | Pictures |
| Memory rose with every page. 21 pages went on listening after they were left, and .NET cleaned up too rarely. After the preview, the newer memory manager of Windows brought the highest point from about 415 to about 300 MB. What is left: it still goes up slowly while another program reads the window, below RemedyOS: [measured](BENCHMARKS.md#remedyos-itself) | Endurance test |
| The same message was stacked when a button was pressed again | Pictures |

## Not tested

- **Any real change with version 4 on a physical PC**
- **A cleanup with real changes on Windows 10 22H2, and on Windows 11 22H2, 23H2, 24H2 and 26H2, and on any x64 PC.** The rules for them were tested with made-up PCs only.
  [A list to go through on a virtual PC](WINDOWS-COMPATIBILITY.md#try-it-on-another-windows) is ready
- **Restarting Windows between a cleanup and going back.** The PCs of GitHub cannot be restarted in the middle of a test. What takes effect only then, such as turning off a part of
  Windows, was compared before a restart only. The same goes for a cleanup that a power cut interrupts: RemedyOS was ended, not the PC
- An update of Windows between two scans, for real. Unit tests change the version of a made-up Windows
- 22 of the 34 app rules and 15 of the 16 startup rules on a PC that has the program: the virtual PC has none of them. Unit tests cover each rule
- **Installing a driver, on any PC, and going back to the one before.** That goes for Windows Update and for the packages of NVIDIA and Intel. Windows Update answered on GitHub's
  PCs that a policy turned it off, so not even a real offer was seen there
- Updating from a published version by the button. 4.1.0-alpha.2 is the first that can do it, so there is nothing newer for it yet
- An installer file that installs something, and app installers of all kinds that stay silent. Whether one shows a window anyway is up to its maker
- Real AMD, Intel Arc and Qualcomm graphics, and PCs with more than one maker other than the laptop
- People who see RemedyOS for the first time
- A real scale of 200 %
- A screen reader by ear. The window tests check that every control has a name
- The administrator prompt of Windows, and what happens after "No", apart from unit tests
- Power Management and the Bad Tweak Detector for real, DISM RestoreHealth, and measuring a real game. No game was started
- A signed package. There is no certificate, so the signing part of the release workflow has never run

On 28 December, the laptop restarted once while window tests ran on it. Why is not known. The tests ran in the sandbox, and it did not happen again in the later rounds.

## One crash without an explanation

On 26 December the app crashed once in a window test, about four seconds after its start, while the Gaming Center opened for the first
time. Windows recorded an access violation below WinUI's layout. There is no memory dump of it, so the cause is **not known**.

It did not come back in 274 fresh starts that open the same page, in more than 3,000 automatic page changes with memory cleaned up at
random moments, or in the final round. The test PC also runs a tool that loads its own code into every program, RemedyOS included.
Whether that had a part in it is not known either. The window tests now keep a memory dump of every crash.

It has not come back in any test of 4.0.0 or 4.1.0 either.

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

## Version 4.0.0

What was really run for 4.0.0 on 27 and 28 December 2026, as it was written then.

### How far each thing of 4.0.0 was tested

| Level | Meaning | What |
| --- | --- | --- |
| **Unit tested** | Rules and calculations, with made-up PCs | All of the engine, detection rules, recovery, comparisons, the app list and its queue |
| **Sandbox tested** | The real app, changes only in memory | Every page, on three PCs: the laptop below and two virtual ones. Applying and restoring the tweaks that fit them |
| **Virtual machine tested** | Real changes on a PC that is thrown away afterwards | Tweaks, apps, repair of Windows, installer, updates from older versions, Smart App Control: [see below](#real-changes-with-400) |
| **Physical hardware tested** | Real changes on a real PC | Seven changes and the installer with 3.0.0-alpha.1, see [the roadmap](../ROADMAP.md#tried-for-real). **None with version 4** |
| **Untested** | | See the end of this page |

| PC | Used for |
| --- | --- |
| GIGABYTE G6 KF laptop: Core i7-13620H (6 fast and 4 efficient cores), RTX 4060 and Intel UHD graphics, 16 GB, Windows 11 Pro 26H2, build 26300 (Insider), x64 | Unit and sandbox tests, speed. Nothing was changed on it, installed or removed |
| Virtual PC of GitHub `windows-latest`: AMD EPYC, no graphics card, no battery, Windows Server 2025, build 26100, x64 | Real changes and sandbox tests |
| Virtual PC of GitHub `windows-11-arm`: no graphics card, no battery, Windows 11 Enterprise 25H2, build 26200, ARM64 | Real changes and sandbox tests |

### Automatic tests of 4.0.0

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

### Real changes with 4.0.0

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

### Not tested with 4.0.0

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
