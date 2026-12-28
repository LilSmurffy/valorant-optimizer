# Windows compatibility

On which Windows the cleanup, telemetry and driver pages offer something, and on which it was really tried. "Offered" and "tried" are two different things, so
they have two columns.

## What the rules were written for

| Release | Build | From revision | Rules |
| --- | --- | --- | --- |
| Windows 10 22H2 | 19045 | 2130 | Yes |
| Windows 11 22H2 | 22621 | 521 | Yes |
| Windows 11 23H2 | 22631 | 2428 | Yes |
| Windows 11 24H2 | 26100 | 1742 | Yes |
| Windows 11 25H2 | 26200 | 6584 | Yes |
| Windows 11 26H2 | 26300 | 9457 | Yes |
| Windows 11 26H1 | 28000 | | No. It is a release of its own for new devices, and not the one before 26H2 |
| A preview of a release in this list | | Below the revision above | Settings only |
| Older releases, and builds that are not in this list | | | No |
| Windows Server | | | No |

The numbers are from Microsoft's lists for [Windows 11](https://learn.microsoft.com/en-us/windows/release-health/windows11-release-information) and
[Windows 10](https://learn.microsoft.com/en-us/windows/release-health/release-information).

**On a Windows without rules** the scan only reads. Nothing can be selected, not by hand, not with a preset file and not on the command line. Rules of a neighbour are
never borrowed. After an update of Windows, an earlier scan and an earlier approval no longer count, and the helper with administrator rights refuses a request that was
made on another build. Everything else in RemedyOS, such as the App Center, the tweaks and undoing, has rules of its own and works on more versions.

Each rule can also need a certain edition, a revision, an app or a capability of the hardware. All 86 with their releases are in [CLEANUP.md](CLEANUP.md).

## What was tried, and how

These words mean exactly this:

| Word | Meaning |
| --- | --- |
| **Real, on a virtual PC** | RemedyOS changed a real Windows that was thrown away afterwards. Windows' own tools compared every value before and after |
| **Sandbox** | The whole app on a real Windows, with changes in memory only |
| **Invented PC** | A unit test with made-up facts about a PC. It shows that the logic is right, and says nothing about that Windows |
| **Not tried** | Nobody has run it there |

One row for each Windows that was used or that the rules claim:

| Windows | Edition, architecture | Apps | Startup | Services | Tasks | Features | Settings | Window |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Windows 11 25H2, 26200 | Enterprise, ARM64 | Real, on a virtual PC | Real, on a virtual PC | Real, on a virtual PC | Real, on a virtual PC | Real, on a virtual PC | Real, on a virtual PC | Sandbox, light, dark, high contrast, 100 to 175 % |
| Windows 11 26H2, 26300 | Pro, x64, a physical laptop | Sandbox | Sandbox | Sandbox | Sandbox | Sandbox | Sandbox | Sandbox |
| Windows 11 25H2, 26200 | Any, x64 | Invented PC | Invented PC | Invented PC | Invented PC | Invented PC | Invented PC | Not tried |
| Windows 11 24H2, 26100 | Any | Invented PC | Invented PC | Invented PC | Invented PC | Invented PC | Invented PC | Not tried |
| Windows 11 23H2, 22631 | Any | Invented PC | Invented PC | Invented PC | Invented PC | Invented PC | Invented PC | Not tried |
| Windows 11 22H2, 22621 | Any | Invented PC | Invented PC | Invented PC | Invented PC | Invented PC | Invented PC | Not tried |
| Windows 10 22H2, 19045 | Any | Invented PC | Invented PC | Invented PC | Invented PC | Invented PC | Invented PC | Not tried |
| Windows Server 2025, 26100 | Datacenter, x64 | Offers nothing, real | Offers nothing, real | Offers nothing, real | Offers nothing, real | Offers nothing, real | Offers nothing, real | Sandbox, light, dark, high contrast, 100 to 175 % |
| Windows Server 2022, 20348 | Datacenter, x64 | Offers nothing, real | Offers nothing, real | Offers nothing, real | Offers nothing, real | Offers nothing, real | Offers nothing, real | Sandbox, light, dark, high contrast, 100 to 175 % |

**Offers nothing, real** means: RemedyOS saw that it has no rules for this Windows, let nothing be selected, and Windows was the same afterwards.

**What "real" covers on Windows 11 ARM64.** The PC is as GitHub makes it, so much of a bought PC is missing. In the run of 28 December 2026:

| | Rules | Changed for real, compared, and put back | The rest of them |
| --- | --- | --- | --- |
| Apps | 34 | 1, Solitaire & Casual Games. Uninstalled for one account, then installed again | 11 were there and left alone, 22 were not on the PC |
| Startup | 16 | 1, an entry of Microsoft Edge that the test had made with Edge's own name and command | 15 were not there |
| Services | 2 | 1 | 1 was kept for something that is in use |
| Tasks | 4 | 1 | 3 were off already |
| Features | 3 | 1, Work Folders | 1 was off already, 1 is not in this Windows |
| Settings | 27 | 20 | 3 were set already, 2 were kept, 2 are not for that PC |

844 states of Windows were compared before and after: every service, task, app, feature and startup entry, and the values of the rules. A program that only called
itself Steam was left alone. A cleanup that was cut off three times, after 10, 14 and 15 values, was noticed and put back each time.

**Known exceptions**

- Windows itself changes the start mode of the service BITS, depending on whether it has something to download. RemedyOS does not touch it, and the comparison leaves it out.
  A few other services and tasks are changed by Windows while a test runs. They only count as Windows' own when its log says that the system did it, or that a
  task switched itself off while it ran, as one for the printer does on Windows Server 2025.
- An app that was uninstalled comes back without its old data, and Windows brings shared parts along that other apps can use too.
- 22 of the 34 apps and 15 of the 16 startup programs have never been on a PC that these tests could change. For them, only the logic is tested.
- Smart App Control, where it is on, does not let the unsigned RemedyOS start. That is true for every row.

Six releases with rules are **not** six tested releases. Whoever reads a green check on GitHub should know: its PCs are Windows Server and one Windows 11, and that is all it says.

### Drivers

| | Search in Windows Update | Installing one driver |
| --- | --- | --- |
| NVIDIA, laptop with Intel graphics | Invented chips and offers in the sandbox | **Not tried** on real hardware |
| AMD, Intel Arc, Qualcomm | Invented chips and offers in unit tests | **Not tried** |
| Virtual PCs of GitHub | Real question. Windows answers that a policy has turned updates off there, and RemedyOS says that | Nothing to install |

So the way through the review, the refusals and the second look are tested, and that a real driver arrives through them is not.

## Try it on another Windows

Thank you for helping. Use a virtual PC or a spare one, never the PC you need. Windows itself comes from
[Microsoft](https://www.microsoft.com/software-download) only. It takes about 40 minutes.

**Before**

1. Take a checkpoint of the virtual PC. Write down what `winver` says, the edition, and `x64` or `ARM64`.
2. Install RemedyOS, or unpack the portable version. Open a terminal in its folder.
3. Save what Windows is like now:

```powershell
.\remedyos-cli.exe snapshot
```

```powershell
Get-Service | Select-Object Name, StartType | Export-Csv before-services.csv; Get-ScheduledTask | Select-Object TaskPath, TaskName, State | Export-Csv before-tasks.csv; Get-AppxPackage | Select-Object Name, Version | Export-Csv before-apps.csv
```

**The list**

| # | Do this | Right when |
| --- | --- | --- |
| 1 | Press Scan my PC | Suggestions appear, and Recent changes stays empty |
| 2 | Clean up Windows, goal Minimal / Advanced, keep everything | The line below the title names your Windows. No row says "Unavailable" without a reason |
| 3 | Open the review, tick one app that you do not need, one setting, one task and one service | The button counts them, and the last question names each |
| 4 | Cancel | Nothing is different |
| 5 | Apply | Each line has a result of its own |
| 6 | Look for yourself: Settings > Apps, `Get-Service`, Task Scheduler | Windows says the same as RemedyOS |
| 7 | Telemetry | The level is the one in Settings > Privacy & security > Diagnostics & feedback |
| 8 | Restart | Start, Settings, the Store, Windows Update, sound and network work |
| 9 | Undo available changes, then install the app again | The three files from above are the same as new ones made now, except for the app's version |
| 10 | Check what you kept: Xbox, Bluetooth, printing, Teams | It works |

**Afterwards:** open an issue with the Windows line from step 2, the architecture, the numbers of the steps that were right or wrong, and the list that **Save the list as text** writes. It holds no
names of accounts or PCs. Please look through it before you attach it. The row above then gets your result, with "real, on a virtual PC" or "real, on a physical PC".
