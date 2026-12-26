# Reference audit

What was looked at before RemedyOs 4 was written, what each project does underneath, and what RemedyOs does with the idea.

The owner of RemedyOs has the permission of both developers, given on Discord, to use their projects as references, on the
condition that they are not copied one-to-one. RemedyOs keeps to that condition in this way:

- The sources were **read, never run**. No script of theirs was started, and nothing they download was downloaded.
- No code, script, table, layout, picture or text was taken over. What counts is the Windows mechanism behind a feature,
  and that was looked up again in Microsoft's own documentation before anything was written.
- Where a project does something that weakens Windows, RemedyOs does not do it at all. The table says so.
- Projects without a licence, and the GPL-3.0 project AutoOS, were only used to learn which features people want.

The research behind single settings is in [TWEAK-CATALOG.md](TWEAK-CATALOG.md).

## Repositories read

All twelve were reachable on 26 December 2026. The version is the newest commit on that day.

| Project | Commit | Licence |
|---|---|---|
| [zoicware/ZOICWARE](https://github.com/zoicware/ZOICWARE) | 2363922 | MIT |
| [zoicware/RepairBadTweaks](https://github.com/zoicware/RepairBadTweaks) | 0afa349 | MIT |
| [zoicware/PowerPlanSettingsEditor](https://github.com/zoicware/PowerPlanSettingsEditor) | bc15755 | MIT |
| [zoicware/ServiceManagerPlus](https://github.com/zoicware/ServiceManagerPlus) | 3f0b270 | MIT |
| [zoicware/RemoveWindowsAI](https://github.com/zoicware/RemoveWindowsAI) | c1c6288 | MIT |
| [zoicware/RemoveAppsPolicyEditor](https://github.com/zoicware/RemoveAppsPolicyEditor) | e61822d | MIT |
| [zoicware/TweakFTH](https://github.com/zoicware/TweakFTH) | a916f42 | MIT |
| [zoicware/UltimateDiskCleanup](https://github.com/zoicware/UltimateDiskCleanup) | f292bad | none |
| [zoicware/DynamicMinServices](https://github.com/zoicware/DynamicMinServices) | 46bd999 | none |
| [zoicware/AppxBackupTools](https://github.com/zoicware/AppxBackupTools) | 5269dbf | none |
| [zoicware/WindowsUpdateManager](https://github.com/zoicware/WindowsUpdateManager) | b7e65ff | none |
| [tinodin/AutoOS](https://github.com/tinodin/AutoOS) | ae501b8 | GPL-3.0 |

## Features

"Already there" means RemedyOs 3.0.0-alpha.1 had it before this audit.

### Finding tweaks that do harm

| | |
|---|---|
| **Reference** | RepairBadTweaks |
| **What it does** | Looks for about forty known values and resets them, all or nothing, from a window with administrator rights. |
| **Windows mechanism** | Boot options in the BCD store, `Session Manager\Memory Management`, `PriorityControl`, `kernel`, TCP global settings, service start types, device state of the HPET. |
| **RemedyOs before** | None. The page Processor only said that RemedyOs has no timer tweak. |
| **Improvement** | An own engine that only looks. It needs no administrator rights to look, shows for each finding what was found, why it is a problem, for which Windows versions, how sure RemedyOs is and where that is documented, and repairs one thing at a time with the original saved first. Unusual is not the same as wrong: values set by a policy, by a PC maker or without a documented problem are shown as notes, without a repair button. |
| **Compatibility** | Windows 10 build 19041 and later. Boot options are read without administrator rights from what the kernel was started with; changing them needs the elevated helper. |
| **Evidence** | [bcdedit /set](https://learn.microsoft.com/windows-hardware/drivers/devtest/bcdedit--set): the four timer options "should only be used for debugging". [Memory management registry keys](https://learn.microsoft.com/windows/win32/memory/memory-management-registry-keys): "no effect on 64-bit systems". [Service host separation](https://learn.microsoft.com/windows/application-management/svchost-service-refactoring). [Multimedia Class Scheduler Service](https://learn.microsoft.com/windows/win32/procthread/multimedia-class-scheduler-service). |
| **Status** | Built in version 4: page Bad Tweak Detector, command `scan`. |

### Editing power plans

| | |
|---|---|
| **Reference** | PowerPlanSettingsEditor; the power plan of AutoOS |
| **What it does** | Lists every setting of a plan, also the hidden ones, by reading the text output of `powercfg /qh`, and writes values back with `powercfg`. |
| **Windows mechanism** | Power policy settings, with a value for the charger and one for the battery. |
| **RemedyOs before** | Seven settings shown for the active plan. Tweaks work in a copy of the plan and only for the charger. |
| **Improvement** | Uses the documented power functions, so it works in every display language. Shows names, explanations, units, limits and possible values as Windows describes them. Every single setting has a saved original. Two plans can be compared. RemedyOs explains what is traded for what and never suggests 100 % minimum speed, idle states off or parking off for everyone. |
| **Compatibility** | Settings this PC does not have are not shown. Windows decides which are hidden. |
| **Evidence** | [Power policy functions](https://learn.microsoft.com/windows/win32/power/power-management-functions), [processor power options](https://learn.microsoft.com/windows-hardware/customize/power-settings/configure-processor-power-management-options), which tells people to ask the maker of the processor before changing them. |
| **Status** | Built in version 4: page Power Management, command `power`. |

### Managing services

| | |
|---|---|
| **Reference** | ServiceManagerPlus, DynamicMinServices |
| **What it does** | The first lists services and drivers and changes start types as TrustedInstaller, by putting its own command into that service. The second starts the PC in Safe Mode, notes which services run there and disables the rest. |
| **Windows mechanism** | Service Control Manager. |
| **RemedyOs before** | List, search, start type with saved original, protected services, what depends on a service. |
| **Improvement** | Start type compared with the original, publisher, account, both directions of dependencies as a tree, how risky it is to switch a service off and why, and a plain note for services people often ask about. |
| **Rejected** | Changing a service as TrustedInstaller, changing permissions, and disabling services by list or by comparison with Safe Mode. Safe Mode leaves out networking, the Store, updates and audio, so the comparison says nothing about what is needed. |
| **Evidence** | [Guidance on disabling system services](https://learn.microsoft.com/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server). It is written for Windows Server, so it was only used as background and is not quoted in the app. |
| **Status** | Built in version 4: page Services. |

### Windows AI

| | |
|---|---|
| **Reference** | RemoveWindowsAI |
| **What it does** | Sets policies, removes protected packages, deletes system files, blocks updates of the parts it removed and runs as TrustedInstaller. |
| **Windows mechanism** | WindowsAI policies, the Recall optional feature, app packages. |
| **RemedyOs before** | Copilot could be removed like any app. |
| **Improvement** | One page with only what Microsoft documents: the policies for Recall, Click to Do, and the AI functions of Paint, the optional feature Recall, and normal removal of the Copilot app. It says when a PC does not have a function at all, and warns that switching Recall off for good deletes its snapshots. |
| **Rejected** | Deleting protected files, removing packages Windows does not let people remove, blocking updates, changing Microsoft Defender or the driver of the AI processor. |
| **Evidence** | [Policy CSP WindowsAI](https://learn.microsoft.com/windows/client-management/mdm/policy-csp-windowsai), [manage Recall](https://learn.microsoft.com/windows/client-management/manage-recall). |
| **Status** | Built in version 4: page Windows AI. |

### Removing apps

| | |
|---|---|
| **Reference** | RemoveAppsPolicyEditor, AppxBackupTools, ZOICWARE |
| **What it does** | The first uses a policy that removes built-in apps, after changing the edition of Windows. The second packs installed apps again and signs them with an own certificate. |
| **Windows mechanism** | `RemoveDefaultMicrosoftStorePackages` policy; app package deployment. |
| **RemedyOs before** | Removal per user with protected apps, dependencies, reinstalling from the files still on the PC or from the Store. |
| **Improvement** | Groups (Windows, Microsoft, optional, PC maker, games, installed by you), size on the drive, whether an app can come back and from where, and a preview before anything is removed. |
| **Rejected** | Changing the Windows edition. Packing apps with an own certificate: people would have to trust that certificate for every program. The policy itself only works on Enterprise and Education. |
| **Evidence** | [Policy-based in-box app removal](https://learn.microsoft.com/windows/configuration/policy-based-inbox-app-removal/), [PackageManager](https://learn.microsoft.com/uwp/api/windows.management.deployment.packagemanager). |
| **Status** | Built in version 4: page Apps & Debloat. |

### Cleaning up the drive

| | |
|---|---|
| **Reference** | UltimateDiskCleanup |
| **What it does** | Ticks the handlers of Disk Cleanup, also the Recycle Bin, earlier Windows versions and driver packages, clears event logs and temporary folders. |
| **Windows mechanism** | Disk Cleanup handlers, Storage Sense, temporary folders. |
| **RemedyOs before** | Preview and removal of temporary files, shader caches, thumbnails and crash dumps. |
| **Improvement** | Large files (only shown, never removed), what uses the drive, and a way into Windows' own cleanup. |
| **Rejected** | Clearing event logs: they are needed to find faults. Emptying the Recycle Bin without asking. Removing driver packages, which breaks going back to an earlier driver. |
| **Evidence** | [Storage Sense policies](https://learn.microsoft.com/windows/client-management/mdm/policy-csp-storage). |
| **Status** | Built in version 4: page Storage. |

### Windows Update

| | |
|---|---|
| **Reference** | WindowsUpdateManager |
| **What it does** | Stops, pauses or blocks updates. |
| **Rejected** | RemedyOs never disables, blocks or weakens Windows Update. It only shows whether a restart is waiting and since when updates were last installed. |
| **Status** | Not built, on purpose. |

### Fault Tolerant Heap

| | |
|---|---|
| **Reference** | TweakFTH |
| **What it does** | Switches a Windows function off that keeps programs alive which crashed several times. |
| **Windows mechanism** | `HKLM\SOFTWARE\Microsoft\FTH`. |
| **Improvement** | Not a tweak: a program that needs it would crash again. System Diagnostics lists the programs Windows currently holds up this way, because that explains slow programs. |
| **Evidence** | [Fault Tolerant Heap](https://learn.microsoft.com/windows/win32/win7appqual/fault-tolerant-heap). |
| **Status** | Built in version 4 as information: page System Diagnostics. |

### Everything in one

| | |
|---|---|
| **Reference** | ZOICWARE, AutoOS |
| **What it does** | Both change some two hundred settings in one go. AutoOS sets up a whole PC, with a benchmark page, a games library and driver installation. |
| **RemedyOs before** | Twenty tweaks with evidence, one at a time or by profile. |
| **Improvement** | More documented settings, a page for each area, comparison of measurements before and after, more launchers. Only settings with a source at Microsoft or at the maker of the part, and each says what it costs. |
| **Rejected** | Switching off Microsoft Defender, User Account Control, updates, Memory Integrity or processor fixes. Scheduler, interrupt and network driver values without documentation. Instructions for the BIOS that lower protection. Downloading and starting programs. |
| **Status** | Built in version 4: 68 tweaks in [TWEAKS.md](TWEAKS.md), and a page for each area. What was left out is in [TWEAK-CATALOG.md](TWEAK-CATALOG.md). |

### Measuring

| | |
|---|---|
| **Reference** | AutoOS (runs PresentMon and compares runs) |
| **Windows mechanism** | Event Tracing for Windows, the providers of DXGI and of the graphics kernel. |
| **RemedyOs before** | Own reader of these events, processor, memory and drive tests, frame pacing test, comparison of two power plans. |
| **Improvement** | Benchmark Lab with named starting points, repeated runs, median and spread. A difference smaller than the spread is called noise. |
| **Evidence** | [Event Tracing for Windows](https://learn.microsoft.com/windows/win32/etw/about-event-tracing). PresentMon (MIT) was not used and is not shipped. |
| **Status** | Built in version 4: page Benchmark Lab. |

## What the research changed in RemedyOs

- `SystemResponsiveness`: Microsoft writes that values below 10 and above 100 are set to 20. The popular value 0 therefore does the
  opposite of what people expect. RemedyOs does not offer the setting, and the detector explains it.
- `SvcHostSplitThresholdInKB`: Windows puts every service in its own process on PCs with more than 3.5 GB of memory, for
  reliability and safety. RemedyOs does not offer to undo that. The detector shows a changed value as a note.
- The memory limits under `Session Manager\Memory Management` have no effect on 64-bit Windows, as Microsoft writes itself. A value
  there is harmless and useless, so the detector says exactly that instead of raising an alarm.
- Many policies found in the reference projects only work in the Enterprise and Education editions. RemedyOs checks the edition and
  does not offer a switch that Windows would ignore.
