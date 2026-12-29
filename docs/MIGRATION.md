# Migration

## From 4.0 to 4.1

Install version 4.1.0 over 4.0.0, or extract the portable ZIP into a new folder. Nothing has to be exported first. Saved originals, profiles, recovery
files, preferences and all commands of 4.0 stay as they are. 4.1 adds files next to them, and 4.0 ignores those when you go back.

4.1 is a preview so far. You find it in the [list of all releases](https://github.com/LilSmurffy/valorant-optimizer/releases), marked "Pre-release".

What is different:

- The pages have new places, as the next table shows. Your start page and the names you know from 4.0 still work, also in Ctrl+K.
- 4.0 never installed drivers. 4.1 can install drivers from Windows Update, NVIDIA and Intel, **after you approved the list**. Nothing else in RemedyOS leads there.
- Since 4.1.0-alpha.2, RemedyOS looks for a new version of itself at each start and loads it. In 4.0 you had to switch the look on, and nothing was ever loaded. It is still only installed when you say
  so. The switch **Automatic updates** in Settings is a new one, so it is on even if you had left the old one off.
- Removing apps, services and startup entries one by one works as before. The cleanup is an extra page that makes one list of all of them.

### Going back to 4.0

1. Undo a cleanup first, under **History & undo**. 4.0 has no page for it.
2. Uninstall RemedyOS in Windows' settings. The installer of 4.0 refuses to replace a newer version. Your saved originals and preferences stay.
3. Install [4.0.0](https://github.com/LilSmurffy/valorant-optimizer/releases/tag/v4.0.0).

With the portable version, just start the old folder again.

### Where the pages are now

No page was taken away. The same table is in the app, on the page Help.

| Page in 4.0 | Now called | Place in the menu |
| --- | --- | --- |
| Home | Home | Home > Start |
| Home, details of the PC and live readings | PC details | Home |
| System Health | PC health | Home |
| Recommendations | Recommendations | Home |
| | **Clean up Windows** (new) | Optimize > Clean up |
| Smart Optimize | Everyday settings | Optimize |
| | **Telemetry & diagnostics** (new) | Optimize > Telemetry |
| Privacy | Privacy | Optimize |
| Power Management | Power | Optimize |
| Personalization | Personalization | Optimize |
| Windows AI | Windows AI | Optimize |
| App Center | App Center | Apps |
| Apps & Debloat | Installed apps | Apps |
| Gaming Center, Library and sessions | Games | Gaming |
| Gaming Center, Recordings, Analysis and Statistics | Benchmarks, with tabs of the same names | Gaming |
| Benchmark Lab | Benchmarks | Gaming |
| | **Drivers** (new) | Drivers |
| Displays & Graphics | Displays & tuning | Drivers |
| Change History | Recent changes | History & undo |
| Backup & Recovery | Restore & backups | History & undo |
| Services | Services | Advanced tools |
| Startup Manager | Startup apps | Advanced tools |
| Scheduled Tasks | Scheduled tasks | Advanced tools |
| Windows Features | Windows features | Advanced tools |
| Tweak Explorer | Tweak Explorer | Advanced tools |
| Profile Manager | Profile Manager | Advanced tools |
| CPU & Memory | CPU & memory | Advanced tools |
| Devices | Devices | Advanced tools |
| Sound | Sound | Advanced tools |
| Storage | Storage | Advanced tools |
| Network | Network | Advanced tools |
| Firmware & Security | Firmware & security | Advanced tools |
| Bad Tweak Detector | Bad Tweak Detector | Advanced tools |
| System Diagnostics | System diagnostics | Advanced tools |
| Windows Tools | Windows tools | Advanced tools |
| Registry Tools | Registry tools | Advanced tools, in the advanced view |
| Settings | Settings | Below the menu |
| About | Help | Below the menu |

### What it looked like, and what it looks like now

Both from the running app in the sandbox, 4.0.0 on the left and 4.1.0 on the right.

| 4.0.0 | 4.1.0 |
| --- | --- |
| Home ![Home of 4.0](images/4.0/dashboard.png) | Home ![Home now](images/home.png) |
| Smart Optimize ![Smart Optimize of 4.0](images/4.0/optimize.png) | Clean up Windows, which is new ![The review of a cleanup](images/cleanup-review.png) |
| Gaming Center ![Gaming Center of 4.0](images/4.0/games.png) | Games ![Games now](images/games.png) |
| Backup & Recovery ![Backup and Recovery of 4.0](images/4.0/recovery.png) | Restore & backups ![Restore and backups now](images/recovery.png) |
| Services ![Services of 4.0](images/4.0/services.png) | Services ![Services now](images/services.png) |

## From RemedyOS 3, or a preview of 4

Install the newest version over the older version, or extract the portable ZIP into a new folder. Nothing has to be exported first.

4.0.0-alpha.1 does not notice by itself that 4.0.0 is there, because its check for updates only compares the numbers. Get it from the
[newest release](https://github.com/LilSmurffy/valorant-optimizer/releases/latest).

| What | What happens |
| --- | --- |
| Saved originals | Version 4 reads the records of version 3 as they are. New records also carry a checksum, and version 3 can still read them |
| Tweaks | All 20 ids stayed the same. What version 3 applied can be restored by version 4 |
| Profiles | Balanced, Gaming and Custom stay. **Aggressive is now called Performance.** Old profile files and preferences with the old name still work |
| Preferences, added games, measurements | Same folder, same files. Version 4 adds files, and leaves the old ones as they are |
| Pages | "Startup and services" and "Apps" are now one page per topic. Dashboard is now called Home, and GPU & Graphics is Displays & Graphics. The start page you chose stays |
| Commands | All commands of version 3 stay |

Going back to version 3 works too. It ignores what it does not know, such as power settings that version 4 changed one by one. So
restore those first.

Tested on throwaway PCs of GitHub with the published installers of 3.0.0-alpha.1 and 4.0.0-alpha.1: the older version changed settings for
real, version 4.0.0 was installed over it, knew the changes, the originals and the preferences, was removed and installed again, and
then put everything back. [The script](../tests/vm/Test-Upgrade.ps1)

## From Valorant Optimizer to RemedyOS

The rest of this page is about the change from Valorant Optimizer, which came with version 3.

### Repository

| Item | Decision |
| --- | --- |
| `legacy/valorant-optimizer` branch | Exact copy of `main` at `v2.1.0`. Never changed |
| `winpulse-v2` branch | RemedyOS development until it was merged into `main` on 26 December 2026 |
| `main` | Changes only through a reviewed pull request |
| Tags and releases | `v1.0.0`, `v2.0.0`, `v2.1.0` and the 2.1.0 release stay as they are |
| Version | RemedyOS starts at **3.0.0**. `v2.0.0` already exists, and a lower number than 2.1.0 would look like a downgrade |
| PowerShell version | Moved to `legacy/` with its history. Its tests still run in CI |

Not done without the owner's approval: merging anything to `main`, renaming the repository, publishing a release.

#### The install line that is already out there

Old instructions run `get.ps1` from `main`, which downloads `Valorant-Optimizer.zip` from the *latest*
release. Two things follow:

1. Since RemedyOS 4.0.0 is the latest release, a **saved copy** of the old `get.ps1` stops with "Problem: … (404) Not Found". It changes nothing.
   RemedyOS 4.0.0 does not bring the old ZIP along, because then the old line would go on starting code from the internet unseen.
2. The `get.ps1` in this repository only prints where to download RemedyOS. It downloads and runs nothing.

**What to do instead:** download `RemedyOs-<version>-win-x64-setup.msi` from the
[newest release](https://github.com/LilSmurffy/valorant-optimizer/releases/latest), compare its checksum, and start it. Whoever wants the old
version finds it in the [release 2.1.0](https://github.com/LilSmurffy/valorant-optimizer/releases/tag/v2.1.0), which stays as it is.

### A PC that already uses Valorant Optimizer

Its saved originals are the only record of how Windows was set up, so these rules hold:

- RemedyOS **never writes to or deletes** `HKLM\SOFTWARE\ValorantOptimizer`.
- The first time RemedyOS changes a machine-wide setting, it imports those originals **first**. Otherwise it
  would mistake already-tweaked values for the originals.
- An original that RemedyOS already holds is never replaced by an import.
- Importing changes no Windows setting. It only fills RemedyOS's own state.
- The old "Valorant Optimizer" power plan is adopted, not duplicated. Restoring returns to the plan that was
  active before Valorant Optimizer, then removes the copy.

Do it by hand with `remedyos-cli import-legacy`, or **History & undo > Restore & backups > Import** in the app. For a version 1 backup file:
`remedyos-cli import-legacy --file <path to state.json>`. Because a file can be edited by anyone, only the registry
values that Valorant Optimizer really used are accepted from it, and its power plan only counts if it has one of the names
Valorant Optimizer gave it ("Valorant Optimizer", or "Valorant G6KF" in 1.0.0).

The old tool's Undo keeps working after an import, because its state is untouched.

Tested for real on a throwaway PC with 2.1.0 from its release page: it changed settings, RemedyOS took over the values from before it, and
Restore brought exactly those back. The same without an import: the first change of RemedyOS takes them over by itself.
