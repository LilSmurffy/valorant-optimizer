# Architecture

How RemedyOs is built, and why. How to build it yourself is in [BUILDING.md](BUILDING.md).

## The parts

```text
RemedyOs.UI  ─┐                          the app, always without administrator rights
RemedyOs.CLI ─┤                          command line, and the helper with administrator rights
              ├─ RemedyOs.Diagnostics    health, recommendations, Bad Tweak Detector, snapshots, crashes
              ├─ RemedyOs.Optimization   the tweak catalog, the engine, profiles, game sessions
              ├─ RemedyOs.Management     services, tasks, startup, apps, features, network, storage
              ├─ RemedyOs.Benchmark      synthetic tests, frame times, comparisons
              ├─ RemedyOs.Gaming         finding games
              ├─ RemedyOs.Hardware       detection and live readings
              ├─ RemedyOs.Recovery       saved originals, history, import and export
              ├─ RemedyOs.Security       protected areas, trust in the helper
              └─ RemedyOs.Core           registry, power plans, preferences, log
```

A project only uses projects further down. The app and the command line use the same engine, so both follow the same rules.

## What happens when you change something

1. **Look.** Every value is read from Windows now. Nothing is remembered from last time.
2. **Fit.** Rules check the hardware, the Windows build and the edition. A tweak that does not fit says why.
3. **Review.** A dialog lists each value before and after, disadvantages, what cannot be undone, and changes of other
   programs that would be overwritten. Nothing happened until here.
4. **Save.** The original goes to the drive and is read back. If that fails, nothing is changed. An original that is
   already there is never replaced. "Did not exist", "was empty" and "had a value" are three different things.
5. **Change.** Only the listed values are written.
6. **Check.** Each value is read back. What Windows did not accept is reported as failed, and the values of that tweak
   are put back.

Doing the same again changes nothing. A dry run (`plan`) does steps 1 to 3.

## Administrator rights

The app never runs with administrator rights. For a machine-wide change it starts `remedyos-cli.exe` through the Windows
prompt, for this one job.

| Danger | What stands against it |
| --- | --- |
| Somebody hands the helper a command | It takes no commands. It takes tweak ids, which it looks up in its own built-in catalog, or a file with single changes |
| The file is swapped after you approved it | The helper gets the SHA-256 of the file you approved, and refuses any other |
| A tweak, profile, recovery file or registry edit touches security | The engine refuses protected areas itself: Defender, firewall, updates, Secure Boot, TPM, Memory Integrity, User Account Control, driver signatures, anti-cheat, Safe Mode, SmartScreen, and keys that can stop or replace programs |
| A game or its anti-cheat sees RemedyOs as an attack | Other programs are asked only for their name, file, times and size, with a right that gives no access to their memory. Nothing is injected. The one thing that can be set is the efficiency mode of background programs you choose |
| Another person on this PC swaps the helper | Its folder and file are checked right before. If other accounts can write there, it does not start |
| Files are swapped between the check and the start | They are held open until the helper is done |
| .NET is told to load foreign code into the helper | The known variables for that are looked for, and the helper does not start |
| A foreign library next to the program | Windows' own libraries are only loaded from `System32` |
| The record of your account is edited to change the whole PC | Entries in it can only lead to settings of the account |

**What remains.** The portable version lies in a folder that you can change, and so can every program you start. Such a
program could replace RemedyOs as a whole and wait until you say "Yes" to Windows. No check inside a program can prevent
that. Use the installer if you want to close this gap: only administrators can write to `Program Files`.

RemedyOs does not use TrustedInstaller, does not take ownership of anything, and does not change permissions.

## Where things are kept

| What | Where |
| --- | --- |
| Saved originals and history | `HKLM\SOFTWARE\RemedyOs` and `HKCU\Software\RemedyOs`, with a checksum and a copy from before the last change |
| Preferences, own profiles, measurements, log | `%LOCALAPPDATA%\LilSmurffy\RemedyOs` |
| Exports, snapshots, reports | `Documents\RemedyOs` |

There is no service, no driver, no startup entry, no account and no tracking. RemedyOs uses the network only when you test a
connection, compare DNS servers, or look for a new version.

## The interface

WinUI 3 stayed, because it already gave everything that version 4 needed: the materials of Windows 11, high-DPI, keyboard
and screen readers, without a browser inside the program.

- **Colors** are in one dictionary with a dark, a light and a high-contrast set. Seven accent colors, or the one of Windows,
  were chosen so that text on them stays readable. Unit tests compute the contrast.
- **Animations** take 120 to 220 ms. They are off when Windows' animation effects are off, or by a switch in the settings.
- **Reading Windows** happens beside the interface. Lists only build the rows that are visible.
- **Live readings** run only while a page shows them, and pause while the window is minimized.
- **Charts** are drawn by RemedyOs itself, with a value under the pointer, arrow keys, and the same numbers as text.

## Tweaks

`src/RemedyOs.Optimization/catalog.json` holds every tweak: id, plain and technical text, disadvantages, risk, evidence, sources,
hardware and Windows rules, conflicts, and the values. The ids never change, because saved originals refer to them. A unit
test makes sure that each entry is complete and that [TWEAKS.md](TWEAKS.md), which is made from it, is up to date.

What was looked at and left out is in [TWEAK-CATALOG.md](TWEAK-CATALOG.md), and what was learned from other projects in
[REFERENCE-AUDIT.md](REFERENCE-AUDIT.md).

## Sandbox

With `--sandbox`, the registry, power plans and everything that changes Windows are replaced by copies in memory. The rest of
the program is the same. Most tests run this way, and it is why RemedyOs can be tried without any risk.
