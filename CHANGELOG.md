# Changelog

## 4.1.0-alpha.2 - 2026-12-30

**A preview, for people who want to try it and say what is wrong.** No driver was installed on real hardware yet, and nobody has updated with the button in RemedyOS, because this is
the first version that has one. If you just want to use RemedyOS, take [4.0.0](https://github.com/LilSmurffy/valorant-optimizer/releases/tag/v4.0.0). [How to go back to it](docs/MIGRATION.md#going-back-to-40)

**You have an older version?** Install this one over it by hand, once more. After that, RemedyOS can update itself. Your saved originals and preferences stay.

New

- **RemedyOS updates itself.** At each start it asks GitHub for a new version, loads it and checks it. Under Settings you see what is new and how far the download is, and one button
  installs it. If the new version cannot be installed or does not start, the one from before comes back. You can also go back later. Switch it off with **Automatic updates**
- **Install files without their windows.** In the App Center, **Install files** takes several EXE, MSI and MSIX files at once, shows who signed them, and installs them one after the
  other. RemedyOS knows three kinds of EXE installers whose makers describe how that works, and leaves out the rest
- **Drivers:** one button loads and installs newer drivers, now also for Wi-Fi, Bluetooth, sound, network and chipset. They come from Windows Update, from NVIDIA (GeForce) and from Intel
  (graphics in the processor and Wi-Fi). For NVIDIA and Intel you choose how much: only the driver, a minimal set, or everything. Before that a restore point, and afterwards a button
  that goes back to the old driver
- **A new look,** inspired by the calm desktops of KDE Plasma and GNOME: the page is a sheet of its own next to a clear menu, with round corners in light and dark
- **Movement like on a spring:** pages, messages and buttons give way and swing back. The graphics chip does the work, and nothing runs while nothing moves. **Less movement** turns it off
- **Own sounds** for clicks, choices and finished work. RemedyOS calculates them itself. A switch in Settings turns them off
- **A font of its own,** CMU Typewriter Text. It comes with RemedyOS and is not installed in Windows. If its file is missing, Windows' own fonts step in

Changed

- **More goes online than before:** the check for a new version is on now and also loads it, and the check for drivers asks NVIDIA and Intel too, when you have a device of theirs.
  [The whole list](docs/GUIDE.md#what-goes-online)
- The page Graphics drivers is called Drivers. Its buttons to the websites of NVIDIA, AMD and Intel are gone. Drivers for AMD come through Windows Update
  only: AMD describes no way to install its package with a choice of parts and without its window, and its website turns programs away
- Less memory after many page changes: about 300 MB at most instead of 415 on the PC it was measured on, and it levels off after a few rounds.
  RemedyOS now uses the newer memory manager of Windows. [Measured](docs/BENCHMARKS.md#remedyos-itself)
- While a screen reader reads the window, memory goes up less than before, but it still does. What is left happens in Windows and its window library, below RemedyOS. Starting RemedyOS again frees it

Tested for real on virtual PCs of GitHub: updates of RemedyOS with the real installer, going back, and a new version that does not start. The search for drivers was tried with the real servers of
NVIDIA and Intel. [All results](docs/TEST-RESULTS.md)

Known problems

- No driver was installed on real hardware yet, and none was taken back. Both were tested with invented devices. Save your work before you try it, and let RemedyOS make the restore point
- **Install files** was only tried in the sandbox. Whether an installer really stays without a window is up to its maker
- Updates of the installed version were tried on Windows Server 2025 only, not on Windows 10 or 11
- The cleanup has rules for six releases of Windows. [It was really tried on one of them](docs/WINDOWS-COMPATIBILITY.md)
- No beginner has tried the new pages yet. [The script for that](docs/USABILITY-TEST.md)
- Not signed, as before. SmartScreen may warn, and Windows does not let RemedyOS start where Smart App Control is on

## 4.1.0-alpha.1 - 2026-12-28

**A preview, for people who want to try it and say what is wrong.** The cleanup was really tried on one release of Windows only, and no graphics driver was installed on real
hardware yet. If you just want to use RemedyOS, take [4.0.0](https://github.com/LilSmurffy/valorant-optimizer/releases/tag/v4.0.0). [How to go back to it](docs/MIGRATION.md#going-back-to-40)

RemedyOS tells you where to start. Scan, look at the list, approve, and undo. Everything of 4.0 is still there:
[where every page is now](docs/MIGRATION.md#where-the-pages-are-now).

New

- **Six places instead of 30 pages in a menu:** Home, Optimize, Apps, Gaming, Drivers, History & undo. What you rarely need is under Advanced tools. Home has one large
  button with the next useful step. Ctrl+K knows the old names too
- **Guided and advanced view,** with a switch on top of every page. Both show the same list. Switching changes nothing
- **Clean up Windows:** suggests apps, startup programs, services, tasks, old parts of Windows and settings that you may not need, 86 rules in all. Seven goals, 14 things to
  keep such as Game Pass, Bluetooth or printing, and own presets. Every line says what stops, what is lost and how to get it back. Apps are never ticked for you
- You approve one exact list. If anything changed meanwhile, RemedyOS does nothing and shows the list again. A cleanup that was cut off is noticed at the next start
- **Telemetry & diagnostics:** what Windows sends now, who decided that, and what can be turned down in Windows, Edge, Visual Studio Code and others
- **Graphics drivers:** every chip with its driver, and where a new one officially comes from. **4.0 never installed drivers. Now Windows Update can install one, after you
  approved exactly that one.** No preset, profile or cleanup ever contains a driver. Everything else opens the page of the maker
- PC health starts with the most important point, puts devices with the same report together, and notices when Windows calls an Xbox Game Bar that is gone
- An own logo, a peak with a pulse at its foot, that moves gently. It stands still when the animations of Windows are off
- Commands `cleanup` and `drivers`, and `restore --app`. Two new tweaks, 73 in all
- **New way online:** Windows Update is asked for graphics drivers when you press the button, or once a week if you switch that on. [The whole list](docs/GUIDE.md#what-goes-online)

Changed

- Many pages have shorter names. Start page, preferences, saved originals, profiles and all commands of 4.0 stay as they are
- Games shows Play first. The gaming profile is a second button, and says that it is only for this time. Recordings, analysis and statistics are on the page Benchmarks
- In the guided view, the last question says in words what happens. The advanced view shows every value
- Home needs a tenth of the processor time and about a quarter less memory than in 4.0, because the live readings are on PC details now. [Measured](docs/BENCHMARKS.md#remedyos-itself)

Fixed

- Without a mouse, only the first row of several lists could be reached, for example in the tweaks. Now Tab gets to everything, on every page
- The keyboard did nothing in a window that came to the front without a click
- Moving between a few pages needs less memory. Through all pages with the keyboard, it levels off at about 420 MB: [measured](docs/BENCHMARKS.md#remedyos-itself)
- Pressing a button again no longer stacks the same message

Tested for real on virtual PCs of GitHub: cleaning up, comparing with before, going back, being cut off, and removing and installing an app.
[All results](docs/TEST-RESULTS.md)

Known problems

- The cleanup has rules for six releases of Windows. [It was really tried on one of them](docs/WINDOWS-COMPATIBILITY.md)
- No graphics driver was installed on real hardware yet. The way to it was tested with invented offers
- No beginner has tried the new pages yet. [The script for that](docs/USABILITY-TEST.md)
- While a screen reader or another program reads the window, memory still goes up slowly with every page. Starting RemedyOS again frees it. This line was missing when the preview was published
- Not signed, as before. SmartScreen may warn, and Windows does not let RemedyOS start where Smart App Control is on
- The check for a new version tells you when 4.1.0 is final. It does not tell you about another preview

## 4.0.0 - 2026-12-28

The first final version of RemedyOS, the native Windows app that Valorant Optimizer became. **Coming from Valorant Optimizer?** Install it, and it takes
over your saved originals: [how](docs/MIGRATION.md). Everything of the previews below is in it. New compared with 4.0.0-alpha.1:

New

- **App Center:** 289 apps in 19 categories, installed, updated and removed through Windows Package Manager. Several at once, with a review
  before, one result for each app afterwards, and Try again for what failed. Also search in everything Windows Package Manager
  knows, collections, lists to take along, browser extensions with their official stores, and links for what is not there
- **Home** says what is in this PC, what is pending, and what was changed last, with an Undo button
- **Sound, Devices, Firmware & Security:** volume and formats, processor cores and interrupts, USB and Bluetooth, BIOS, Secure Boot, TPM and Smart App
  Control. Displays & Graphics shows every screen with refresh rate, scale and HDR, and every driver with the page of its maker
- **Windows Tools:** Windows checks and repairs its own files (DISM and SFC), with the real progress and result. Opens 30 tools of Windows
- **Gaming Center:** covers, Play through the launcher, recordings, comparison of two recordings, and statistics over time
- The menu has groups that open and close. Three new tweaks for File Explorer, 71 in all
- Commands `apps` and `windows`
- **New ways online, and only these:** the App Center asks the catalog of Windows Package Manager for versions once you agree or choose Check now,
  and for what you search in the whole catalog. When you install or update, installers come from their publishers. Repairing the store of system files
  asks Windows Update. RemedyOS itself still sends nothing about you, and all other pages work offline. [The whole list](docs/GUIDE.md#what-goes-online)
- When RemedyOS cannot start, it says why. Each start writes a small log without the names of the account and the PC. The guide explains
  [what to do when Windows blocks it](docs/GUIDE.md#when-windows-blocks-remedyos)

Changed

- RemedyOS leaves a setting alone when a policy on the PC already decides about it, and does not offer policies on PCs that a company looks after
- Services of PC makers that control fans and temperature are protected. Bluetooth and printing are marked as a high risk
- On PCs with Modern Standby, Power Management says which sleep settings have no effect
- Widgets are left to Windows where current versions of Windows 11 guard that choice
- Libraries of Microsoft and others keep the signature of their maker. The download is about 10 MB smaller, and the start takes about
  [0.4 seconds longer](docs/BENCHMARKS.md#remedyos-itself)
- The installer stops with an explanation when Smart App Control is on, because Windows would not let an unsigned version start
- The name is written RemedyOS. Files, folders and saved records keep the old spelling, so that everything older still works

Fixed

- The check for updates did not see that a final version is newer than its own preview. **4.0.0-alpha.1 therefore does not tell you about 4.0.0.**
  Install 4.0.0 over it by hand
- With `--json`, some commands wrote a sentence instead of an empty list when there was nothing to do

Tested for real for the first time, on virtual PCs of GitHub that are thrown away: applying and restoring the tweaks, ending RemedyOS in the
middle of a change, installing, updating and removing apps, repairing Windows, and updating from 2.1.0, 3.0.0-alpha.1 and 4.0.0-alpha.1.
[All results](docs/TEST-RESULTS.md)

Known problems

- **Not signed.** SmartScreen may warn. On PCs with Smart App Control switched on, Windows does not let RemedyOS start
- Not tested: Windows 10, AMD Ryzen processors, AMD graphics, Intel Arc, desktop PCs, a physical ARM64 PC, and frame times of a real game
- Copies of the old install line for Valorant Optimizer (`get.ps1`) stop with an error, because the newest release is now RemedyOS.
  [What to do instead](docs/MIGRATION.md#the-install-line-that-is-already-out-there)
- One crash in a window test of the first preview [has no explanation](docs/TEST-RESULTS.md#one-crash-without-an-explanation). It did not come back

## 4.0.0-alpha.1 - 2026-12-27

Everything of version 3 stays, with a new look and many more things to see, explain and undo. [What was tested](docs/TEST-RESULTS.md):
all of it in the sandbox, no change on a real Windows yet.

New

- **A new look.** Dark and light colors of its own, seven accent colors or the one of Windows, a menu in five groups, a command
  palette (Ctrl+K), messages that leave by themselves, and animations that can be switched off
- **System Health** looks at protection, updates, drives, devices and crashes, and gives no score. **Recommendations** come from the
  hardware, say why, and can be hidden
- **68 tweaks** instead of 20. Each one says what it brings, what it costs, how it works, how well that is supported (A, B or C), and
  where it was tried. 66 other popular settings were looked at and [left out, with the reason](docs/TWEAK-CATALOG.md)
- **Profiles** Competitive, Performance, Battery Saver, Privacy and Minimal. Own profiles can be made, copied, compared, exported
- **Power Management:** every setting of every plan with an explanation, for charger and battery. Copy plans, compare them, put
  single settings back
- **Gaming Center:** also the EA app, Ubisoft Connect and the Xbox app. Finds the program of more Steam games. Sessions can switch
  the power plan and slow down background programs that you choose. Measurements keep percentiles, hitches and how busy the PC was
- **Bad Tweak Detector:** 33 checks. Says what was found, why it matters, how sure it is, and where that is documented. Only looks,
  until you allow corrections
- **Benchmark Lab:** snapshots with several rounds, before and after a change. Only a difference beyond chance counts. Export as
  JSON and CSV. New test: how long a program takes to start
- **System Diagnostics:** crashes and errors that Windows recorded, what slowed down its start, crash files, programs that Windows
  holds up, and a report without the names of the account and the PC
- **Windows AI** and **Personalization,** with documented settings only
- **Change History:** every click with all its parts, and what something else changed since
- Services: file, publisher, risk, and a tree of what needs what. Startup: missing programs, and what each one used. Apps: kinds,
  sizes, and whether an app can come back. Privacy: which apps may use what. Network: comparison of DNS servers with what each one
  says about privacy, connection history. Storage: large files, and what belongs to Windows
- Commands: `health`, `advice`, `scan`, `power`, `profiles`, `drift`, `lab`, `problems`, `report`

Changed

- The profile Aggressive is now called Performance. Old profile files still work
- The page "Startup and services" is now three pages. Apps and Windows Features have a page each
- Saved originals carry a checksum. Records of version 3 are still read
- Before Windows asks for administrator rights, RemedyOs checks who could have changed the helper, and holds its files

Fixed

- Two crashes while closing the window, and one while choosing something in a list that was just read again
- In rare cases, the program did not end after its window was closed. It did nothing, but kept about 240 MB of memory until the user
  signed out
- What was ticked in a list could get lost when the list was read again
- A page could show how things were before a change, or the values of another power plan, when an older reading ended last
- Settings, profiles and measurements could not be saved while another program, such as a virus scanner, had their file open for a
  moment. Measurements that cannot be read are no longer written over
- Boot options were called unreadable when one of them was not set

Known problems

- Version 4 was only tried in the sandbox. No tweak and no other change was made on a real Windows yet. Make a backup, start with one
  small change, and look at the result before you make more
- In one window test, the app crashed while the Gaming Center opened. It did not happen again, and
  [the cause is not known](docs/TEST-RESULTS.md#one-crash-without-an-explanation)
- Updating an installed version 3 was not tested. Windows 10, AMD, Intel Arc, desktop PCs and real ARM64 PCs were not tested either

## 3.0.0-alpha.1 - 2026-12-26

Valorant Optimizer becomes **RemedyOs** (planned as WinPulse): a native Windows app for more than one game. See [ROADMAP.md](ROADMAP.md) for
what is still missing.

New

- App with 14 pages, in dark and light: Dashboard, Optimize, Games, Processor and memory, Graphics, Storage, Network, Apps,
  Startup and services, Privacy, Registry (advanced mode), Benchmark, Recovery and Settings
- Command line tool `remedyos-cli.exe`, and a sandbox mode that changes nothing
- An installer, and a portable version with the same files. See the [user guide](docs/GUIDE.md) and the
  [list of all tweaks](docs/TWEAKS.md)
- Profiles: Balanced, Gaming, Aggressive, Custom. Every change is shown before it happens
- Each tweak can be restored by itself. RemedyOs notices when something else changed a value later
- Finds Steam, Epic Games, Battle.net, Minecraft and Roblox games next to Valorant, also Roblox started through launchers
  such as Froststrap and Bloxstrap. Other games can be added by hand
- Game sessions: settings that go back by themselves when the game ends
- Frame times and 1% lows of a running game, from Windows' own events
- 13 new tweaks: 12 for privacy, and hardware-accelerated graphics scheduling. Those above low risk need an extra tick
- Services, scheduled tasks, startup apps, Windows features, Store apps, DNS, page file and single registry values. Each
  change is shown first, and the original is saved
- Vanguard, Easy Anti-Cheat, BattlEye and Windows Security cannot be switched off: not their services, not their startup entries
- Removes only the user's own temporary files, after showing what they are
- Snapshots, Windows restore points, profile files, and an update check that is off by default
- Recovery files can be imported again, and list the commands to go back without RemedyOs. A saved power plan can be imported
- A damaged or deleted record of originals is noticed, blocks changes, and can be repaired
- A check whether every saved original can go back, and a tick for a restore point before risky changes
- Tests for processor, memory, storage, graphics, connection and idle use, which say so when a difference is only noise.
  The graphics test does exact arithmetic, so that a driver cannot shorten it
- Advice when User Account Control is off

Changed

- All seven tweaks keep their ids and values
- Originals are written to the drive and read back before the first change
- Only machine-wide changes get administrator rights, not the whole program
- Backups of Valorant Optimizer 1.x and 2.x are taken over, and stay untouched
- The PowerShell version moved to `legacy`

Removed

- The line that downloaded and started the program. `get.ps1` now only says where to download
- `tools\Publish.ps1`, which pushed straight to `main`. Releases are now prepared as drafts by GitHub Actions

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
