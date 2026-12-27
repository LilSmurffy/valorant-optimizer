# Migration

## From RemedyOS 3 to 4

Install version 4 over version 3, or extract the portable ZIP into a new folder. Nothing has to be exported first.

| What | What happens |
| --- | --- |
| Saved originals | Version 4 reads the records of version 3 as they are. New records also carry a checksum, and version 3 can still read them |
| Tweaks | All 20 ids stayed the same. What version 3 applied can be restored by version 4 |
| Profiles | Balanced, Gaming and Custom stay. **Aggressive is now called Performance.** Old profile files and preferences with the old name still work |
| Preferences, added games, measurements | Same folder, same files. Version 4 adds files, and leaves the old ones as they are |
| Pages | "Startup and services" and "Apps" are now one page per topic. The start page you chose stays |
| Commands | All commands of version 3 stay |

Going back to version 3 works too. It ignores what it does not know, such as power settings that version 4 changed one by one. So
restore those first.

Tested: unit tests with records and profiles of version 3, and `check` on a PC with 7 originals that 3.0.0-alpha.1 had really
saved. **Not tested:** installing version 4 over an installed version 3.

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

1. Pre-releases change nothing, because GitHub does not count them as the latest release.
   When RemedyOS 3.0.0 becomes the latest release, copies of the old `get.ps1` would get a 404. Either attach
   `Valorant-Optimizer.zip` (2.1.0) to the release as well, or accept the error message.
2. After the merge, `get.ps1` only prints where to download RemedyOS. It downloads and runs nothing.

### A PC that already uses Valorant Optimizer

Its saved originals are the only record of how Windows was set up, so these rules hold:

- RemedyOS **never writes to or deletes** `HKLM\SOFTWARE\ValorantOptimizer`.
- The first time RemedyOS changes a machine-wide setting, it imports those originals **first**. Otherwise it
  would mistake already-tweaked values for the originals.
- An original that RemedyOS already holds is never replaced by an import.
- Importing changes no Windows setting. It only fills RemedyOS's own state.
- The old "Valorant Optimizer" power plan is adopted, not duplicated. Restoring returns to the plan that was
  active before Valorant Optimizer, then removes the copy.

Do it by hand with `remedyos-cli import-legacy`, or **Backup & Recovery > Import** in the app. For a version 1 backup file:
`remedyos-cli import-legacy --file <path to state.json>`. Because a file can be edited by anyone, only the registry
values that Valorant Optimizer really used are accepted from it, and its power plan only counts if it has one of the names
Valorant Optimizer gave it ("Valorant Optimizer", or "Valorant G6KF" in 1.0.0).

The old tool's Undo keeps working after an import, because its state is untouched.
