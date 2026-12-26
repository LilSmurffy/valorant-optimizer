# Migration from Valorant Optimizer to RemedyOs

## Repository

| Item | Decision |
| --- | --- |
| `legacy/valorant-optimizer` branch | Exact copy of `main` at `v2.1.0`. Never changed |
| `winpulse-v2` branch | RemedyOs development until it was merged into `main` on 26 December 2026 |
| `main` | Changes only through a reviewed pull request |
| Tags and releases | `v1.0.0`, `v2.0.0`, `v2.1.0` and the 2.1.0 release stay as they are |
| Version | RemedyOs starts at **3.0.0**. `v2.0.0` already exists, and a lower number than 2.1.0 would look like a downgrade |
| PowerShell version | Moved to `legacy/` with its history. Its tests still run in CI |

Not done without the owner's approval: merging anything to `main`, renaming the repository, publishing a release.

### The install line that is already out there

Old instructions run `get.ps1` from `main`, which downloads `Valorant-Optimizer.zip` from the *latest*
release. Two things follow:

1. Pre-releases change nothing, because GitHub does not count them as the latest release.
   When RemedyOs 3.0.0 becomes the latest release, copies of the old `get.ps1` would get a 404. Either attach
   `Valorant-Optimizer.zip` (2.1.0) to the release as well, or accept the error message.
2. After the merge, `get.ps1` only prints where to download RemedyOs. It downloads and runs nothing.

## A PC that already uses Valorant Optimizer

Its saved originals are the only record of how Windows was set up, so these rules hold:

- RemedyOs **never writes to or deletes** `HKLM\SOFTWARE\ValorantOptimizer`.
- The first time RemedyOs changes a machine-wide setting, it imports those originals **first**. Otherwise it
  would mistake already-tweaked values for the originals.
- An original that RemedyOs already holds is never replaced by an import.
- Importing changes no Windows setting. It only fills RemedyOs's own state.
- The old "Valorant Optimizer" power plan is adopted, not duplicated. Restoring returns to the plan that was
  active before Valorant Optimizer, then removes the copy.

Do it by hand with `remedyos-cli import-legacy`, or **Recovery > Import** in the app. For a version 1 backup file:
`remedyos-cli import-legacy --file <path to state.json>`. Because a file can be edited by anyone, only the registry
values that Valorant Optimizer really used are accepted from it, and its power plan only counts if it has one of the names
Valorant Optimizer gave it ("Valorant Optimizer", or "Valorant G6KF" in 1.0.0).

The old tool's Undo keeps working after an import, because its state is untouched.
