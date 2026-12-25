# Audit of Valorant Optimizer 2.1.0

What the project was before WinPulse, what is worth keeping, and what changes. Audited at commit
`043abad` (tag `v2.1.0`). All 18 of its own tests passed before any change was made.

## Structure

| File | Role |
| --- | --- |
| `Valorant-Optimizer.ps1` | Menu and command line: Check, Apply, Undo, Fps, Test |
| `lib/Engine.ps1` | Detection, tweak rules, saved originals, apply and undo |
| `tweaks.json` | Seven tweaks: three power-plan, four registry |
| `tools/Get-ValorantFps.ps1` | Reads the performance summary Valorant writes to its own logs |
| `tools/Test-FramePacing.ps1` | Synthetic frame-pacing test that compares power plans in A B B A order |
| `tests/Run-Tests.ps1` | Rules on made-up PCs, save and restore on a throwaway registry key |
| `get.ps1`, `Start.cmd`, `tools/Publish.ps1` | Install line, launcher, release script |

History: three commits, tags `v1.0.0`, `v2.0.0`, `v2.1.0`, one GitHub release (`v2.1.0`).

## How it works

- **Power tweaks** never edit the user's plan. The engine duplicates it, changes plugged-in (AC) values on
  the copy, and activates the copy.
- **Registry tweaks** save the original value before the first write, and never save it twice.
- **State** is JSON in `HKLM\SOFTWARE\ValorantOptimizer`, value `State`. Only administrators can write it:
  `{ originalPlan, ourPlan, registry: [{ path, key, type, original }] }`. `original: null` means the value
  did not exist.
- **Version 1 state** was a file, `backups\state.json`, with the same shape but no `type`.
- **Rules** (`Get-Decision`) are pure logic, so they can be tested with invented hardware.

## Kept

| Behaviour | Where it lives now |
| --- | --- |
| All seven tweak ids, values and "already fine" rules | `src/WinPulse.Optimization/catalog.json` |
| Work on a copy of the power plan | `OptimizationEngine` |
| Save the original once, before writing | `OptimizationEngine`, `WinPulse.Recovery` |
| Read everything back after applying | `OptimizationEngine` |
| Leave AMD core parking alone (X3D needs it) | Catalog rule `intelHybrid` and tests |
| Skip per-user tweaks in another user's admin window | `Applicability` |
| Valorant log reader | `WinPulse.Gaming/ValorantLogReader.cs` |
| Frame-pacing test and mirrored plan order | `WinPulse.Benchmark` |
| Advice on refresh rate, memory, battery, antivirus | `WinPulse.Optimization/Advice.cs` |

## Problems found, and what WinPulse does instead

| Problem | WinPulse |
| --- | --- |
| State does not record *which* tweaks are active, so a value that changed later cannot be told apart from a tweak that was never chosen | Records each applied tweak, and reports **Changed since** |
| Undo is all or nothing | Each tweak can be restored alone |
| Undoing the GPU preference writes back the whole text, dropping other options changed since | Only the `GpuPreference` part is restored |
| Applying again deletes and re-copies the plan, dropping the user's own edits to it | The existing copy is updated in place |
| No lock, so two windows can interleave | One system-wide lock around every change |
| An interrupted run leaves no trace | A tweak is marked *pending* before the first write |
| The whole menu runs as administrator | Only machine-wide changes are elevated, and only by tweak id |
| `irm ... \| iex` runs whatever is on the branch, with no integrity check | Releases with SHA-256 checksums |
| One game | Several games, detected from launcher data |

## Removed, and why

- **`get.ps1` as an installer.** It downloads and immediately runs code. The file stays at the same address
  so old instructions do not break, but it now only explains where to get WinPulse.
- **`tools/Publish.ps1`.** It pushes straight to `main` and publishes in one step. Releases are now built by
  GitHub Actions and need approval. The old script is in the `legacy/valorant-optimizer` branch.

Nothing else was removed. The PowerShell version keeps working from `legacy/`.
