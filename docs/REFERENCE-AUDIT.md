# Reference audit

What was looked at before RemedyOS 4 was written, what each project does underneath, and what RemedyOS does with the idea.

The owner of RemedyOS has the permission of both developers, given on Discord, to use their projects as references, on the
condition that they are not copied one-to-one. RemedyOS keeps to that condition in this way:

- The sources were **read, never run**. No script of theirs was started, and nothing they download was downloaded.
- No code, script, table, layout, picture or text was taken over. What counts is the Windows mechanism behind a feature,
  and that was looked up again in Microsoft's own documentation before anything was written.
- Where a project does something that weakens Windows, RemedyOS does not do it at all. The table says so.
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

"Already there" means RemedyOS 3.0.0-alpha.1 had it before this audit.

### Finding tweaks that do harm

| | |
|---|---|
| **Reference** | RepairBadTweaks |
| **What it does** | Looks for about forty known values and resets them, all or nothing, from a window with administrator rights. |
| **Windows mechanism** | Boot options in the BCD store, `Session Manager\Memory Management`, `PriorityControl`, `kernel`, TCP global settings, service start types, device state of the HPET. |
| **RemedyOS before** | None. The page Processor only said that RemedyOS has no timer tweak. |
| **Improvement** | An own engine that only looks. It needs no administrator rights to look, shows for each finding what was found, why it is a problem, for which Windows versions, how sure RemedyOS is and where that is documented, and repairs one thing at a time with the original saved first. Unusual is not the same as wrong: values set by a policy, by a PC maker or without a documented problem are shown as notes, without a repair button. |
| **Compatibility** | Windows 10 build 19041 and later. Boot options are read without administrator rights from what the kernel was started with; changing them needs the elevated helper. |
| **Evidence** | [bcdedit /set](https://learn.microsoft.com/windows-hardware/drivers/devtest/bcdedit--set): the four timer options "should only be used for debugging". [Memory management registry keys](https://learn.microsoft.com/windows/win32/memory/memory-management-registry-keys): "no effect on 64-bit systems". [Service host separation](https://learn.microsoft.com/windows/application-management/svchost-service-refactoring). [Multimedia Class Scheduler Service](https://learn.microsoft.com/windows/win32/procthread/multimedia-class-scheduler-service). |
| **Status** | Built in version 4: page Bad Tweak Detector, command `scan`. |

### Editing power plans

| | |
|---|---|
| **Reference** | PowerPlanSettingsEditor; the power plan of AutoOS |
| **What it does** | Lists every setting of a plan, also the hidden ones, by reading the text output of `powercfg /qh`, and writes values back with `powercfg`. |
| **Windows mechanism** | Power policy settings, with a value for the charger and one for the battery. |
| **RemedyOS before** | Seven settings shown for the active plan. Tweaks work in a copy of the plan and only for the charger. |
| **Improvement** | Uses the documented power functions, so it works in every display language. Shows names, explanations, units, limits and possible values as Windows describes them. Every single setting has a saved original. Two plans can be compared. RemedyOS explains what is traded for what and never suggests 100 % minimum speed, idle states off or parking off for everyone. |
| **Compatibility** | Settings this PC does not have are not shown. Windows decides which are hidden. |
| **Evidence** | [Power policy functions](https://learn.microsoft.com/windows/win32/power/power-management-functions), [processor power options](https://learn.microsoft.com/windows-hardware/customize/power-settings/configure-processor-power-management-options), which tells people to ask the maker of the processor before changing them. |
| **Status** | Built in version 4: page Power Management, command `power`. |

### Managing services

| | |
|---|---|
| **Reference** | ServiceManagerPlus, DynamicMinServices |
| **What it does** | The first lists services and drivers and changes start types as TrustedInstaller, by putting its own command into that service. The second starts the PC in Safe Mode, notes which services run there and disables the rest. |
| **Windows mechanism** | Service Control Manager. |
| **RemedyOS before** | List, search, start type with saved original, protected services, what depends on a service. |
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
| **RemedyOS before** | Copilot could be removed like any app. |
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
| **RemedyOS before** | Removal per user with protected apps, dependencies, reinstalling from the files still on the PC or from the Store. |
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
| **RemedyOS before** | Preview and removal of temporary files, shader caches, thumbnails and crash dumps. |
| **Improvement** | Large files (only shown, never removed), what uses the drive, and a way into Windows' own cleanup. |
| **Rejected** | Clearing event logs: they are needed to find faults. Emptying the Recycle Bin without asking. Removing driver packages, which breaks going back to an earlier driver. |
| **Evidence** | [Storage Sense policies](https://learn.microsoft.com/windows/client-management/mdm/policy-csp-storage). |
| **Status** | Built in version 4: page Storage. |

### Windows Update

| | |
|---|---|
| **Reference** | WindowsUpdateManager |
| **What it does** | Stops, pauses or blocks updates. |
| **Rejected** | RemedyOS never disables, blocks or weakens Windows Update. It only shows whether a restart is waiting and since when updates were last installed. |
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
| **RemedyOS before** | Twenty tweaks with evidence, one at a time or by profile. |
| **Improvement** | More documented settings, a page for each area, comparison of measurements before and after, more launchers. Only settings with a source at Microsoft or at the maker of the part, and each says what it costs. |
| **Rejected** | Switching off Microsoft Defender, User Account Control, updates, Memory Integrity or processor fixes. Scheduler, interrupt and network driver values without documentation. Instructions for the BIOS that lower protection. Downloading and starting programs. |
| **Status** | Built in version 4: 68 tweaks in [TWEAKS.md](TWEAKS.md), and a page for each area. What was left out is in [TWEAK-CATALOG.md](TWEAK-CATALOG.md). |

### Measuring

| | |
|---|---|
| **Reference** | AutoOS (runs PresentMon and compares runs) |
| **Windows mechanism** | Event Tracing for Windows, the providers of DXGI and of the graphics kernel. |
| **RemedyOS before** | Own reader of these events, processor, memory and drive tests, frame pacing test, comparison of two power plans. |
| **Improvement** | Benchmark Lab with named starting points, repeated runs, median and spread. A difference smaller than the spread is called noise. |
| **Evidence** | [Event Tracing for Windows](https://learn.microsoft.com/windows/win32/etw/about-event-tracing). PresentMon (MIT) was not used and is not shipped. |
| **Status** | Built in version 4: page Benchmark Lab. |

## Second review, for version 4.0.0

Five references, read on 27 December 2026. As before, sources were read and never run, no installer or package of these projects
was downloaded, and no code, catalogue, text, picture or power plan was taken over. "ID" is the part of RemedyOS that covers the same
Windows setting. Features are compared by the setting they change, not by their name, so that nothing exists twice.

| Reference | Revision | Licence | How it was used |
|---|---|---|---|
| [ChrisTitusTech/winutil](https://github.com/ChrisTitusTech/winutil/tree/aae4578) | aae4578, 21 December 2026 | MIT | Source read |
| [tinodin/AutoOS](https://github.com/tinodin/AutoOS/tree/ae501b8) | ae501b8, 19 December 2026 | GPL-3.0 | Source read for features only |
| [Synergy-Tweaks/SynToolkit](https://github.com/Synergy-Tweaks/SynToolkit/tree/a1c053a) | a1c053a, 27 December 2026 | GPL-3.0, parts MIT | Source read for features only |
| [farag2/Sophia-Script-for-Windows](https://github.com/farag2/Sophia-Script-for-Windows/tree/61c407c) | 61c407c, 27 December 2026 | MIT | Source read |
| [fsosx.com](https://fsosx.com/) | Page of 27 December 2026, release R13 | PolyForm, not commercial | Public description only, as inspiration for the layout |

### Taken up

| Feature and source | Evidence | ID in RemedyOS | Decision | Risk | Test |
|---|---|---|---|---|---|
| Choose many apps, install them together ([winutil](https://github.com/ChrisTitusTech/winutil/blob/aae4578/config/applications.json), SynToolkit) | [WinGet COM API](https://github.com/microsoft/winget-cli/tree/master/src/Microsoft.Management.Deployment) | page App Center, command `apps` | Own catalogue, every id and publisher checked against WinGet. winutil calls `winget.exe` and reads its text; RemedyOS uses the structured API. | An installer changes the PC and has no undo. Every app is reviewed first. | Unit `PackageTests`; window `AppCenter`; real cycle on a throwaway VM |
| Reusable app lists (winutil, Import and Export) | – | App Center, export and import | Own versioned format that holds ids and sources only. A list never contains commands or addresses. | A foreign list could name unwanted apps, so it is previewed and only selected. | Unit `AppListFile`; window `AppCenter` |
| Update several apps at once (winutil, SynToolkit) | WinGet COM API | App Center, Updates | Built. Only what the user reviewed; no "update everything" in the background. | No way back to the old version. The review says so. | Window `AppCenter`; VM |
| Panel of Windows tools (winutil, "Legacy Windows Panels") | [ms-settings](https://learn.microsoft.com/windows/apps/develop/launch/launch-settings-app) | page Windows Tools | Built with a fixed list of Windows' own programs and pages. | None, it only opens them. | Window `Tools` |
| SFC and DISM (winutil, SynToolkit) | [Repair a Windows image](https://learn.microsoft.com/windows-hardware/manufacture/desktop/repair-a-windows-image), [sfc](https://learn.microsoft.com/windows-server/administration/windows-commands/sfc) | page Windows Tools, helper operation `repair-windows` | Built as four fixed operations in the helper, with real progress and the real exit code. Both projects start them one after the other whatever happens; RemedyOS shows each result. | Takes long; replaces damaged system files. Asked first. | Unit `RepairToolTests`; window `Tools`; VM |
| Undo one change, or go back to the original (SynToolkit, history) | – | pages Change History and Backup & Recovery | Was there. New: Home names the last session and undoes it, and an undone run can be done again. | – | Window `Home`, `Recovery` |
| Switch quickly between power plans (SynToolkit) | [Power management functions](https://learn.microsoft.com/windows/win32/power/power-management-functions) | page Power Management | Was there, with a way back to the plan before. | – | Window `Power`, `PowerCompare` |
| Displays with refresh rate, scale and HDR (AutoOS, SynToolkit) | [QueryDisplayConfig](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-querydisplayconfig) | page Displays & Graphics | Built, reading only. Changing opens Windows Settings, which goes back by itself when a picture stays black. | None | Unit `DisplayTests`; window `Displays` |
| Sound devices and their formats (AutoOS, SynToolkit) | [Core Audio](https://learn.microsoft.com/windows/win32/coreaudio/core-audio-apis-in-windows-vista) | page Sound | Built: volume and mute can be changed, formats are shown. | Loud sound by surprise, so volume only moves by the user's hand. | Unit `SoundTests`; window `Sound` |
| Pages for the hardware, grouped as cards (AutoOS: Scheduling, Devices, BIOS) | [Processor information](https://learn.microsoft.com/windows/win32/api/sysinfoapi/nf-sysinfoapi-getlogicalprocessorinformationex), [Configuration Manager](https://learn.microsoft.com/windows/win32/api/cfgmgr32/) | pages Devices and Firmware & Security | Built, reading only: core layout, interrupts, Bluetooth, USB, firmware. AutoOS writes interrupt affinity and BIOS variables; RemedyOS never does. | None | Unit `DeviceTests`; window `Devices` |
| Browse games as covers and start them (AutoOS, SynToolkit) | – | page Gaming Center | Built with pictures that the launchers already keep on this PC, and an own picture without them. Play goes through the launcher. | None. Nothing is added to the game. | Unit `LauncherTests`, `RecordingTests`; window `Covers` |
| Explorer without advertising, hidden files, open at This PC (Sophia: `OneDriveFileExplorerAd`, `HiddenItems`, `OpenFileExplorerTo`) | [File Explorer in Windows](https://support.microsoft.com/windows/file-explorer-in-windows-ef370130-1cca-9dc5-e0df-2f7416fe1cb1) | `no-explorer-ads`, `show-hidden-files`, `explorer-this-pc` | Three new choices, for one user, never part of a profile. | Hidden files can be deleted by accident. | Unit `CatalogTests`; VM, values before and after |
| Check of build and edition before a choice is offered (Sophia) | [Policy CSP](https://learn.microsoft.com/windows/client-management/mdm/policy-configuration-service-provider) | `Applicability` | Was there: a switch that this Windows would ignore is not offered, and the page says why. | – | Unit `ApplicabilityTests` |
| First screen with state, recent changes and shortcuts (fsosx.com "Dash", SynToolkit Home) | – | page Home | Own layout around three questions: which hardware, what is pending, how to undo. | – | Window `Home` |

### Already covered by the same Windows setting

| Reference | ID in RemedyOS |
|---|---|
| winutil: consumer features, activity history, telemetry, delivery optimization, widgets, end task, long paths, dark theme, file extensions, taskbar centered, task view, mouse acceleration, sticky keys, Game Mode, visual effects | `no-consumer-content`, `no-activity-history`, `required-diagnostics-only`, `no-update-sharing`, `no-widgets`, `end-task-button`, `long-paths`, `dark-mode`, `show-file-endings`, `taskbar-left`, `no-task-view-button`, `steady-mouse`, `no-shift-popups`, `game-mode`, `no-window-animation`, `quick-menus` |
| Sophia: `AdvertisingID`, `FeedbackFrequency`, `WindowsWelcomeExperience`, `WindowsTips`, `SettingsSuggestedContent`, `AppsSilentInstalling`, `WhatsNewInWindows`, `BingSearch`, `LanguageListAccess`, `StartRecommendationsTips`, `StartAccountNotifications`, `GPUScheduling`, `XBOXGameBar`, `Autoplay`, `WindowsAI` | `no-advertising-id`, `no-feedback-requests`, `no-setup-reminders`, `no-windows-suggestions`, `no-tailored-experiences`, `no-web-search`, `no-language-list`, `no-start-tips`, `gpu-scheduling`, `no-controller-game-bar`, `no-background-recording`, `no-autoplay`, page Windows AI |
| AutoOS, SynToolkit: DNS, adapters, services, startup apps, uninstalling apps, drive cleanup, benchmark | pages Network, Services, Startup Manager, Apps & Debloat, Storage, Benchmark Lab |

### Rejected

| Idea | Where | Why not |
|---|---|---|
| Turning off or loosening Defender, Core Isolation, mitigations, UAC, SmartScreen, or the firewall | SynToolkit "Security", AutoOS, fsosx.com, Sophia (as an option) | RemedyOS never weakens protection. It shows the state and opens Windows Security. |
| Turning BitLocker off | winutil | Protects the data when a laptop is stolen, and has no proven effect on games. |
| Stopping or blocking updates, resetting Windows Update by deleting its folders | winutil, AutoOS | Security updates stay on. Windows has its own troubleshooter for updates. |
| Services set to manual or disabled from a list | winutil, SynToolkit, fsosx.com | Breaks printing, Bluetooth, the Store or cooling controls on some PCs, without a measured gain. RemedyOS changes one service at a time, with its dependencies shown. |
| Turning IPv6 or Teredo off, preferring IPv4 | winutil | [Microsoft advises against it](https://learn.microsoft.com/troubleshoot/windows-server/networking/configure-ipv6-in-windows). Teredo is off by itself when it is not needed. |
| Service host splitting | winutil | See above, under "What the research changed". |
| Turning multiplane overlay off for everybody | winutil | Not documented by Microsoft, adds delay in windowed games. Only a trial for a flickering screen, so it belongs into support and not into a list of tweaks. |
| Forcing classic sleep (S3) with `PlatformAoAcOverride` | winutil | Not documented. Firmware made for Modern Standby may not wake up. |
| Interrupt affinity, MSI mode, timer and boot values, controller polling | AutoOS | Shown where Windows reports it. Changing it without documentation can make a PC unbootable. |
| Writing BIOS variables through the firmware interface | AutoOS | A wrong value can make the PC unusable. RemedyOS only reads what Windows reports. |
| Trimmed graphics drivers | SynToolkit, AutoOS | The package is then no longer the one the maker signed and tested. RemedyOS links to the maker. |
| Ready-made power plans of other people, "Ultimate Performance" for everybody | SynToolkit, winutil | Made for other processors. The plan of the PC maker stays, and RemedyOS changes a copy. |
| Removing Edge or OneDrive by force | winutil, fsosx.com | Windows offers no supported way everywhere. OneDrive can be uninstalled like any app. |
| Adobe address block list, Razer and Logitech blocks, O&O ShutUp10 | winutil | Editing the hosts file for other companies, and starting programs of others with their own rules. |
| More text on a blue screen (`DisplayParameters`) | Sophia, winutil | Microsoft does not document the value. System Diagnostics already shows the same parameters from the Windows log. |
| Cursors, wallpapers, file associations, automatic sign-in | Sophia, winutil | Not related to what RemedyOS is for. Automatic sign-in stores the password. |
| Modified Windows images, playbooks, partitioning | fsosx.com, AutoOS, SynergyOS | Outside of what can be undone. RemedyOS works on the Windows that is there. |
| Audio mixer that keeps the volume of every app | SynToolkit | Windows has it. Doing it again needs a program that always runs. |

## Third review, for version 4.1.0: cleanup, telemetry and graphics drivers

Read on 28 December 2026, under the same rules as above. Nothing was run and nothing was downloaded that these projects download.

| Reference | Revision | Licence | How it was used |
|---|---|---|---|
| [Raphire/Win11Debloat](https://github.com/Raphire/Win11Debloat/tree/3d9cf04) | 3d9cf04, 27 December 2026 | MIT | Source read |
| [ChrisTitusTech/winutil](https://github.com/ChrisTitusTech/winutil/tree/aae4578) | aae4578, 21 December 2026 | MIT | Source read again, for its lists of apps and services |
| [farag2/Sophia-Script-for-Windows](https://github.com/farag2/Sophia-Script-for-Windows/tree/61c407c) | 61c407c, 27 December 2026 | MIT | Source read again, for its checks of the build |
| [undergroundwires/privacy.sexy](https://github.com/undergroundwires/privacy.sexy/tree/7b956f3) | 7b956f3, 18 April 2025 | AGPL-3.0 | Source read for ideas only |
| [builtbybel/CrapFixer](https://github.com/builtbybel/CrapFixer/tree/58e280a) | 58e280a, 8 October 2026 | MIT | Source read |
| [HawaiiBeach/TinyNvidiaUpdateChecker](https://github.com/HawaiiBeach/TinyNvidiaUpdateChecker/tree/b661309) | b661309, 16 December 2026 | GPL-3.0 | Source read for ideas only |
| [Orbmu2k/nvidiaProfileInspector](https://github.com/Orbmu2k/nvidiaProfileInspector/tree/98b3749) | 98b3749, 20 December 2026 | MIT | Source read |

### Compared

| Question | How the references do it | RemedyOS |
|---|---|---|
| Which apps can go? | Win11Debloat has 164 apps, of which 82 are chosen from the start, among them apps of other companies. CrapFixer and winutil have lists of names too | 34 rules, each with what stops and what is lost. No app is ever ticked from the start, and an app that another one needs stays |
| For whom? | Win11Debloat can also remove apps for every account and for accounts that are made later | For the signed-in account only. The rest is shown and never changed |
| How does it come back? | Win11Debloat has a file for each registry setting that sets the standard of Windows. privacy.sexy has a second script for most of its scripts | The exact state from before is saved for each setting, service, task and feature, and compared after going back. "The standard of Windows" is not what the user had |
| Which Windows? | Win11Debloat has a lowest and a highest build for some features, Sophia one script for each release | Six releases in one list, with exceptions for revision and edition. On any other Windows the scan only reads |
| Are there scripts from the internet? | CrapFixer loads its rules from GitHub each time it runs. The quick start of Win11Debloat is a line that downloads and runs it | Rules are part of the program, have a version, and are tested. No script is run at all |
| Telemetry | Win11Debloat switches off eight tasks, privacy.sexy also blocks addresses in the hosts file and switches services off | Documented settings only, for Windows, Edge, Visual Studio Code and others. Two scheduled tasks that report usage, each with its reason. No hosts file, no firewall rules |
| Which driver fits? | TinyNvidiaUpdateChecker asks two websites of others which chip it is, and builds the address of the download at NVIDIA itself | The hardware IDs of Windows, and Windows Update as the only source of an installation. Since the version after 4.1.0-alpha.1 also NVIDIA and Intel, [see below](#fourth-review-for-the-version-after-410-alpha1) |
| A smaller driver | TinyNvidiaUpdateChecker unpacks the package and leaves parts out | The parts are explained, with what is lost without them. The package stays whole, because a changed one is no longer what its maker tested |
| Driver settings | NVIDIA Profile Inspector writes profiles of the driver, also ones that NVIDIA does not document | The five driver profiles use documented settings of Windows, and name what to choose in the program of the maker |

### Taken up

- **Say what a default means, and what the other choice costs** (privacy.sexy). Every rule has "what stops", "data lost" and "way back".
- **Check the build before offering something** (Sophia). One answer for the window, the command line, imported files and the helper.
- **Laptop first** (TinyNvidiaUpdateChecker keeps the parts for switchable graphics on laptops). RemedyOS prefers the maker of the laptop, and refuses an offer that
  names only the chip and not this model.
- **Installed next to offered, before anything happens** (TinyNvidiaUpdateChecker).

### Rejected

| Feature | Source | Reason |
|---|---|---|
| Working as TrustedInstaller, changing owners and permissions | privacy.sexy, Win11Debloat for Edge | Goes around the protection of Windows itself, and nothing puts the permissions back. |
| Switching off parts of Defender, SmartScreen or Windows Update | privacy.sexy | RemedyOS never weakens protection. |
| Blocking addresses of Microsoft | privacy.sexy | The same addresses serve updates, sign-in and the Store. Faults look like a broken PC. |
| Removing Edge by force | Win11Debloat, winutil | No supported way outside of the European Economic Area. Other programs need its WebView. |
| Rules that are loaded at run time | CrapFixer | What was reviewed is not what runs. |
| Asking an AI service about the PC | CrapFixer | Sends what is on the PC to another company. |
| Taking driver packages apart, or installing older drivers | TinyNvidiaUpdateChecker | See above. Going back is a function of Windows. |
| Undocumented driver flags | NVIDIA Profile Inspector | Nobody can say what they do with the next version. |
| Tasks `UsbCeip`, `MapsUpdateTask`; the features Internet Printing Client and XPS Document Writer | Win11Debloat, winutil and others | See [TWEAK-CATALOG.md](TWEAK-CATALOG.md#cleanup). |

### Win11Debloat issue 386, as a test case

[The issue](https://github.com/Raphire/Win11Debloat/issues/386): after Xbox Game Bar was removed, Windows asks for an app that opens `ms-gamingoverlay` each time a game
starts. The project solved it by registering another program for these links. In the files that do this, two link names were mixed up at the time of the review, also in the
file that should undo it.

RemedyOS keeps the parts of Xbox and Game Bar as long as *Game Pass and Xbox* or *Recording and streaming* is ticked, never redirects a link, and has a check on the page PC health:
when the link exists and the app behind it does not, it names this state and offers to install Game Bar again. A unit test covers the state from the issue.

## Fourth review, for the version after 4.1.0-alpha.1

29 December 2026. This time the descriptions of the makers counted, and no source of another project was read for it.

| Idea from | Taken up | Left out |
|---|---|---|
| NVCleanstall, a program without public source | Choosing between only the driver, a minimal set and everything, before the installation. RemedyOS passes the names of the parts to NVIDIA's own installer, [as NVIDIA describes it](https://docs.nvidia.com/datacenter/tesla/driver-installation-guide/windows.html) | Unpacking the package and changing it. It then no longer carries the signature that says it comes from NVIDIA |
| KDE Plasma and GNOME | A page that floats next to the menu, lists in round boxes, calm colors with one accent | Their code, pictures, icons and names |
| The sounds of the Xbox | That a menu answers with a short, soft tone | Every recording. The tones are calculated from sine waves, with a melody of their own |

## What the research changed in RemedyOS

- `SystemResponsiveness`: Microsoft writes that values below 10 and above 100 are set to 20. The popular value 0 therefore does the
  opposite of what people expect. RemedyOS does not offer the setting, and the detector explains it.
- `SvcHostSplitThresholdInKB`: Windows puts every service in its own process on PCs with more than 3.5 GB of memory, for
  reliability and safety. RemedyOS does not offer to undo that. The detector shows a changed value as a note.
- The memory limits under `Session Manager\Memory Management` have no effect on 64-bit Windows, as Microsoft writes itself. A value
  there is harmless and useless, so the detector says exactly that instead of raising an alarm.
- **Widgets:** the reference projects switch them off with the policy `AllowNewsAndInterests`. On current versions of Windows 11 that no longer works:
  a driver of Windows (UCPD) refuses this value from every program, also with administrator rights. RemedyOS found that out by trying it on a
  throwaway PC, says so, and names the switch in Windows Settings. It does not touch the driver.
- Many policies found in the reference projects only work in the Enterprise and Education editions. RemedyOS checks the edition and
  does not offer a switch that Windows would ignore.
