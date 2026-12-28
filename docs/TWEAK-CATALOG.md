# Research behind the tweaks

What was looked at for RemedyOS 4, and what became of it. The settings that are in the app are explained one by one in
[TWEAKS.md](TWEAKS.md). This page has the ones that are **not** in the app, with the reason.

| | Count |
|---|---|
| Looked at | 138 |
| In the app as a tweak | 73 |
| Left out | 67 |

## How the evidence is sorted

| Class | Meaning | In the app |
|---|---|---|
| A | The maker documents what the setting does. That proves what it does, not that anything gets faster. | yes |
| B | A benefit was measured, and the measurement can be repeated. | yes |
| C | It depends on the PC, or a benefit is plausible but nobody has shown one. | yes, and it says so |
| D | Without effect today, disproven, unsupported, or harmful. | never as a tweak |

"No documentation found" means: not found in Microsoft's own documentation in December 2026. It does not prove that a
setting does nothing. It means that RemedyOS could not explain honestly what it does, or promise that it can be undone.

**Detector** means that RemedyOS does not offer the setting, but the Bad Tweak Detector looks for it, because other tools set it.

## Processor, timers and scheduling

| Candidate | What people expect | What was found | Decision |
|---|---|---|---|
| `bcdedit useplatformclock`, `useplatformtick` | lower latency | Microsoft: such options ["should only be used for debugging"](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/bcdedit--set). | D, detector |
| `bcdedit disabledynamictick` | even frame times | Same page, same words. The processor can no longer rest properly, which costs battery and boost headroom. | D, detector |
| `bcdedit tscsyncpolicy` | exact timers | Same page. For finding faults in hardware. | D, detector |
| A program that holds the timer at 0.5 ms | less input lag | Since Windows 10 2004 the request of one program [no longer changes the timer of the others](https://learn.microsoft.com/en-us/windows/win32/api/timeapi/nf-timeapi-timebeginperiod). It only costs power. | D, detector |
| `GlobalTimerResolutionRequests` | brings the old behavior back | No documentation found for normal PCs. | D, detector |
| `SystemResponsiveness` 0 | all of the processor for the game | Values below 10 [are treated as 20](https://learn.microsoft.com/en-us/windows/win32/procthread/multimedia-class-scheduler-service), so 0 does the opposite of what is promised. | D, detector |
| `SystemResponsiveness` 10 | the same, done right | Only concerns programs that registered with MMCSS. No gain could be shown. | left out |
| MMCSS task "Games": `Priority`, `GPU Priority`, `Scheduling Category` | more priority for games | Only works for threads that join the task "Games" themselves, and few games do. | left out |
| `NetworkThrottlingIndex` ffffffff | lower ping | No current documentation found. Concerns traffic while multimedia plays. | D, detector |
| `PowerThrottlingOff` | full speed for everything | Takes away the [quality of service levels](https://learn.microsoft.com/en-us/windows/win32/procthread/quality-of-service) that keep background programs off the P-cores. | D, detector |
| Maximum processor state below 100 % | cooler | Works, but often stays behind by accident and then costs a lot of speed. | detector |
| Minimum processor state 100 % | no slow clock | More heat and less boost on laptops. With 5 % and awake P-cores together, a synthetic test on one laptop ran 5 to 16 % better. | D, detector |
| Core parking off for every core | all cores ready | On some Ryzen X3D processors parking picks the right cores for a game. RemedyOS only keeps P-cores of Intel hybrids awake. | left out |
| Idle states off | no delay when waking up | The processor then never rests. Heat, noise, less boost. | D, detector |
| `HIGH` or `REALTIME` priority for a game | more frames | Microsoft: use high [with care, realtime almost never](https://learn.microsoft.com/en-us/windows/win32/procthread/scheduling-priorities). It can block input and sound. | D, detector |
| `csrss.exe` `PerfOptions` | faster input | No documentation found. Changes a critical part of Windows. | D, detector |
| `ThreadDpcEnable` 0 | lower latency | Drivers' work then [runs at a higher level](https://learn.microsoft.com/en-us/windows-hardware/drivers/kernel/introduction-to-threaded-dpcs) and blocks more. | D, detector |
| `FeatureSettingsOverride` 3 | speed without Spectre protection | Switches off a protection. RemedyOS never does that. | D, detector |
| HPET switched off in Device Manager | even frame times | Windows uses the clock of the processor anyway. | D, detector |
| `SvcHostSplitThresholdInKB` | fewer processes | Splitting services [is deliberate](https://learn.microsoft.com/en-us/windows/application-management/svchost-service-refactoring): one that crashes no longer takes others along. | D, detector |
| Large numbers in `MouseDataQueueSize`, `KeyboardDataQueueSize` | faster input | The length of a queue, not a delay. Too small loses input. | D, detector |
| `RawMouseThrottle*` | faster input in the background | No documentation found. | detector |
| Cooling policy "active" | higher clocks | No page of Microsoft found that explains the number. It is on the Power Management page, without advice. | left out |

## Memory and storage

| Candidate | What people expect | What was found | Decision |
|---|---|---|---|
| `LargeSystemCache` | faster | For file servers. Takes memory away from programs. | D, detector |
| `DisablePagingExecutive` | nothing is swapped out | Made for debugging drivers. | D, detector |
| `ClearPageFileAtShutdown` | tidier | A security setting that makes every shutdown slow. | detector |
| `IoPageLockLimit`, `SecondLevelDataCache` | faster | Belong to Windows versions of twenty years ago. | D, detector |
| `NonPagedPoolLimit`, `PagedPoolLimit`, `SystemPages` and similar | more memory | Microsoft: they [have no effect on 64-bit Windows](https://learn.microsoft.com/en-us/windows/win32/memory/memory-management-registry-keys). | D, detector |
| No page file | no writing to the drive | Windows [needs it](https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/introduction-to-the-page-file) for its promise of memory and for crash reports. Games end with "out of memory". | D, detector |
| Emptying the standby list on a timer | more free memory | The list is cache that Windows gives away at once when it is needed. Emptying it means reading everything again. | D, detector |
| Trimming working sets | more free memory | The programs read it back in a moment later. | D |
| SysMain (Superfetch) off | less disk use | It also does memory compression. No gain on an SSD could be shown. | D, detector |
| `EnablePrefetcher` 0 | less disk use | Programs start slower. | D, detector |
| `NtfsDisableLastAccessUpdate` | fewer writes | Windows [manages this by itself](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/fsutil-behavior) on today's systems. | left out |
| 8.3 names off | faster folders | Real for folders with very many files. Old installers can fail. | left out |
| Storage Sense by policy | more space | Deletes files by itself. RemedyOS shows files before anything is deleted. | left out |
| Memory compression off | less processor use | More swapping instead. No gain could be shown. | D |

## Network

| Candidate | What people expect | What was found | Decision |
|---|---|---|---|
| TCP auto-tuning off | lower ping | Makes downloads slow. Microsoft's advice is [to leave it on "normal"](https://learn.microsoft.com/en-us/troubleshoot/windows-server/networking/receive-window-auto-tuning-for-http). | D, detector |
| `TcpAckFrequency`, `TCPNoDelay` | lower ping | Concern TCP. Nearly every fast game uses UDP. | D, detector |
| Fixed MTU values | fewer lost packets | The right value depends on the connection. A wrong one breaks websites. | D |
| Interrupt moderation off | lower latency | Depends on the adapter, and costs processor time. No gain could be shown. | left out |
| "QoS reserves 20 % of the connection" | faster downloads | Windows only sets it aside for programs that ask for it, and lends it out meanwhile. | D |
| Wi-Fi at full power | steadier Wi-Fi | Already the default while plugged in. | left out |
| IPv6 off | faster browsing | Microsoft [advises against it](https://learn.microsoft.com/en-us/troubleshoot/windows-server/networking/configure-ipv6-in-windows): parts of Windows may stop working. | D |

## Games and graphics

| Candidate | What people expect | What was found | Decision |
|---|---|---|---|
| Game Bar removed by policy | more frames | The setting ["AllowGameDVR"](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-applicationmanagement) also takes away what people use. Switching off background recording is enough. | left out |
| "Optimizations for windowed games" and variable refresh rate as two tweaks | two improvements | Both live in one value of the registry. RemedyOS has the documented half and keeps the other as it is. | merged |
| `OverlayTestMode` 5 | no flicker | Switches off a part of the picture path that saves power and delay. A last resort against faulty drivers. | detector |
| Fullscreen optimizations off for every game | lower latency | Today's version is as fast as real fullscreen. It is a setting for one game with problems. | detector |
| `TdrDelay`, `TdrLevel` | no driver crashes | Hides crashes and can freeze the screen. | detector |
| MSI mode by hand | lower latency | Drivers of today choose it themselves. A wrong choice stops the PC from starting. | D |
| Shader cache without a limit | fewer stutters | Belongs to the driver. No documented switch in Windows. | left out |

## Windows, privacy and looks

| Candidate | What people expect | What was found | Decision |
|---|---|---|---|
| `TurnOffWindowsCopilot` | no Copilot | [Deprecated](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowsai), and only for the old sidebar. Copilot is an app now: remove it on the page Installed apps. | D |
| Policies in the part of the registry for one user | no Spotlight, no tips | Normal accounts may not write there, and some need Enterprise. The ordinary settings do the same. | left out |
| Cloud notifications off | quiet | Breaks chat, mail and two-factor messages. | left out |
| Clipboard history off | privacy | It stays on the PC. RemedyOS switches off the part that goes to the cloud. | left out |
| Find my device off | privacy | Helps when a laptop is stolen. "No location" says that it stops too. | left out |
| More text on a blue screen (`DisplayParameters`) | easier diagnosis | Microsoft does not document the value. System Diagnostics already shows the same parameters from the Windows log. | left out |
| Error reporting off | quiet | Takes away the reports that explain crashes. System Diagnostics uses them. | D, detector |
| Automatic archiving of apps off | apps stay | Only concerns apps that have not been used for a long time. | left out |
| Account information for apps off | privacy | Breaks signing in to some Store apps. Windows has a switch for each app. | left out |
| Map updates off | less traffic | The Maps app is gone. | D |
| OneDrive switched off by policy | faster | Remove the app instead, if you do not use it. | left out |
| The old context menu through a class id | one click less | A side effect of how Windows looks for programs, not a setting. No documentation found. | left out |
| `StartupDelayInMSec` | faster sign-in | No documentation found. All startup programs at once make the desktop slower at first. | left out |
| Search without waiting (`DisableBackoff`) | faster search | Indexing then competes with the game. | D, detector |
| Recently added apps, flashing taskbar buttons, notifications of OneDrive in Explorer | quiet | No documentation found for the values. | left out |
| "Take ownership" in the context menu | full control | Makes it easy to break the protection of Windows itself. | D |

## Cleanup

What was looked at for the page *Clean up Windows* and is not a rule. The rules themselves are in [CLEANUP.md](CLEANUP.md).

| Candidate | What people expect | What was found | Decision |
|---|---|---|---|
| Task `UsbCeip` | less telemetry | It belongs to the Customer Experience Improvement Program like `Consolidator`, which has a rule. No current page of Microsoft was found that says what this one still does. | left out |
| Task `MapsUpdateTask` | less traffic | Only has something to do when maps were downloaded for use without internet. Nothing to gain without them, and old maps with them. | left out |
| Feature "Internet Printing Client" | fewer parts | Printers that were added with a web address stop working. No description of Microsoft was found that calls it unneeded. | left out |
| Feature "XPS Document Writer" | fewer parts | Saves files when somebody asks it to, and does nothing otherwise. | left out |
| Services `DiagTrack`, `dmwappushservice` | no telemetry | Microsoft does not describe switching them off as the way to send less. The documented setting for the amount of data has a rule. RemedyOS shows the services, and says that a running service does not prove that something is sent. | shown only |
| Services from ready-made lists | more memory | Lists are made on another PC. The [guidance of Microsoft](https://learn.microsoft.com/en-us/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server) is for servers and says for most services not to touch them. Two services have a rule, and one of them, the Print Spooler, is never ticked by itself. | left out |
| Xbox Game Bar and its helpers | more frames | Windows calls it when a game starts, and asks for an app when it is gone ([issue 386](https://github.com/Raphire/Win11Debloat/issues/386)). Switching off background recording has no such effect. | left out |
| Trial versions of antivirus programs | quiet | Removing protection is a decision for the user in Windows Settings, never part of a list. | left out |
| Programs of the PC maker | more memory | They can control fans, battery limits and hotkeys. Listed and explained, never suggested. | left out |
| Removing apps for new accounts | clean from the start | Changes what other people on this PC get, and Windows has no simple way back. | shown only |

## Never, whatever it brings

These are left out for safety and were not measured: switching off or weakening Defender, the firewall, Windows Update,
Secure Boot, the TPM, Memory Integrity, User Account Control, driver signatures or anti-cheat programs. A setting
that touches them is refused by the engine itself, also when it comes from a profile, a recovery file or the registry page.
