# What the cleanup can change

Made from the rules in the app by `build\New-CleanupList.ps1`. Do not edit it by hand.

There are 86 rules, version 1.0, last reviewed on 2026-12-28. Each one names exactly one thing. RemedyOS does not guess: what no rule names is never
suggested. A rule only fits Windows 10 22H2 and Windows 11 22H2 to 26H2, and those marked *Windows 11* only the latter. On every other Windows, RemedyOS shows the
list and selects nothing.

The number of rules says nothing about your PC. Most of these things are on no single PC together, and the app counts what it finds on yours.

## How many, by kind and preset

The first number is what a preset proposes, the second what it only shows for you to decide. **Apps are never ticked by a preset,** because the data of an app is
lost with it: a proposed app is a suggestion that you tick yourself.

| | Rules | Safe Essentials | Balanced | Competitive Gaming | Laptop | Privacy | Minimal / Advanced |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Apps | 34 | 0 + 0 | 17 + 13 | 12 + 10 | 15 + 13 | 3 + 3 | 27 + 7 |
| Startup | 16 | 7 + 6 | 13 + 1 | 13 + 2 | 13 + 2 | 2 + 0 | 13 + 3 |
| Services | 2 | 0 + 0 | 0 + 0 | 0 + 1 | 0 + 0 | 0 + 0 | 1 + 1 |
| Scheduled tasks | 4 | 0 + 0 | 0 + 3 | 1 + 1 | 0 + 3 | 2 + 0 | 3 + 1 |
| Windows features | 3 | 0 + 0 | 0 + 1 | 0 + 0 | 0 + 0 | 0 + 2 | 0 + 3 |
| Settings | 27 | 5 + 8 | 11 + 8 | 7 + 8 | 5 + 10 | 20 + 4 | 20 + 7 |
| **All** | **86** | 12 + 14 | 41 + 26 | 33 + 22 | 33 + 28 | 27 + 9 | 64 + 22 |

**Custom** starts empty. By risk: 75 low, 10 moderate, 1 high.

## Apps

Only for your account. Other accounts, and what Windows keeps for new ones, stay as they are. An app marked *gone* is no longer in the Microsoft Store, so it may not come back.

### Games and promotions

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Candy Crush Saga](https://apps.microsoft.com/detail/9NBLGGH18846) | Candy Crush Saga is gone for your account. Nothing else in Windows needs it. **Lost:** Progress that is not linked to an account. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `king.com.CandyCrushSaga_kgqvnymyfvs32` |
| [Candy Crush Soda Saga](https://apps.microsoft.com/detail/9NBLGGH1ZRPV) | Candy Crush Soda Saga is gone for your account. Nothing else in Windows needs it. **Lost:** Progress that is not linked to an account. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `king.com.CandyCrushSodaSaga_kgqvnymyfvs32` |
| [TikTok](https://apps.microsoft.com/detail/9NH2GPH4JZS4) | TikTok is gone for your account. Nothing else in Windows needs it. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `BytedancePte.Ltd.TikTok_6yccndn6064se` |
| [Facebook](https://apps.microsoft.com/detail/9WZDNCRFJ2WL) | Facebook is gone for your account. Nothing else in Windows needs it. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Facebook.Facebook_8xx8rvfyw5nnt` |
| [Instagram](https://apps.microsoft.com/detail/9NBLGGH5L9XT) | Instagram is gone for your account. Nothing else in Windows needs it. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Facebook.InstagramBeta_8xx8rvfyw5nnt` |
| [Disney+](https://apps.microsoft.com/detail/9NXQXXLFST89) | Disney+ is gone for your account. Nothing else in Windows needs it. **Lost:** Downloaded films and series. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Disney.37853FC22B2CE_6rarf9sa4v8jt` |
| [Prime Video](https://apps.microsoft.com/detail/9P6RC76MSMMJ) | Prime Video is gone for your account. Nothing else in Windows needs it. **Lost:** Downloaded films and series. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `AmazonVideo.PrimeVideo_pwbj9vvecjh7j` |
| [LinkedIn](https://apps.microsoft.com/detail/9WZDNCRFJ4Q7) | LinkedIn is gone for your account. Nothing else in Windows needs it. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `7EE7776C.LinkedInforWindows_w1wdnht996qgy` |
| [Solitaire & Casual Games](https://apps.microsoft.com/detail/9WZDNCRFHWD2) | Solitaire & Casual Games is gone for your account. Nothing else in Windows needs it. **Lost:** Progress and statistics that are not linked to a Microsoft account. |  | Balanced, Laptop, Minimal / Advanced | `Microsoft.MicrosoftSolitaireCollection_8wekyb3d8bbwe` |

### News, tips and help

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Microsoft News](https://apps.microsoft.com/detail/9WZDNCRFHVFW) | Microsoft News is gone for your account. Nothing else in Windows needs it. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Microsoft.BingNews_8wekyb3d8bbwe` |
| [MSN Weather](https://apps.microsoft.com/detail/9WZDNCRFJ3Q2) | MSN Weather is gone for your account. Nothing else in Windows needs it. **Lost:** Your saved places. |  | Minimal / Advanced | `Microsoft.BingWeather_8wekyb3d8bbwe` |
| [Microsoft Bing](https://apps.microsoft.com/detail/9NZBF4GT040C) | The search of Windows shows fewer results from the web. Finding files, apps and settings keeps working. |  | Privacy, Minimal / Advanced | `Microsoft.BingSearch_8wekyb3d8bbwe` |
| [Tips](https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features) *(gone)* | Tips is gone for your account. Nothing else in Windows needs it. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Microsoft.Getstarted_8wekyb3d8bbwe` |
| [Feedback Hub](https://apps.microsoft.com/detail/9NBLGGH4R32N) | You cannot send feedback to Microsoft with Windows + F. People who test Windows previews need it. **Lost:** Drafts that were not sent. |  | Balanced, Privacy, Minimal / Advanced | `Microsoft.WindowsFeedbackHub_8wekyb3d8bbwe` |
| [Get Help](https://apps.microsoft.com/detail/9PKDZBMV1H3T) *(Moderate risk)* | Some "Get help" links and troubleshooters in Settings open nothing until it is installed again. |  | none, choose it yourself | `Microsoft.GetHelp_8wekyb3d8bbwe` |

### Apps Microsoft has given up

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Cortana](https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features) *(gone)* | Cortana is gone for your account. Nothing else in Windows needs it. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Microsoft.549981C3F5F10_8wekyb3d8bbwe` |
| [Skype](https://support.microsoft.com/en-us/skype/skype-is-retiring-in-may-2025-what-you-need-to-know-2a7d2501-427f-485e-8be0-2068a9f90472) *(gone)* | Skype is gone for your account. Nothing else in Windows needs it. **Lost:** Messages that were only stored here. Save them first. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Microsoft.SkypeApp_kzf8qxf38zg5c` |
| [Mixed Reality Portal](https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features) | A Windows Mixed Reality headset does not work without it. |  | Balanced, Laptop, Minimal / Advanced | `Microsoft.MixedReality.Portal_8wekyb3d8bbwe` |
| [Paint 3D](https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features) *(gone)* | Paint 3D is gone for your account. Nothing else in Windows needs it. |  | Minimal / Advanced | `Microsoft.MSPaint_8wekyb3d8bbwe` |
| [3D Viewer](https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features) *(gone)* | 3D Viewer is gone for your account. Nothing else in Windows needs it. |  | Minimal / Advanced | `Microsoft.Microsoft3DViewer_8wekyb3d8bbwe` |
| [Print 3D](https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features) *(gone)* | Print 3D is gone for your account. Nothing else in Windows needs it. | Printing and scanning | Minimal / Advanced | `Microsoft.Print3D_8wekyb3d8bbwe` |
| [Maps](https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features) *(gone)* | Maps is gone for your account. Nothing else in Windows needs it. **Lost:** Your saved places and downloaded maps. |  | Minimal / Advanced | `Microsoft.WindowsMaps_8wekyb3d8bbwe` |
| [People](https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features) *(gone)* | People is gone for your account. Nothing else in Windows needs it. **Lost:** Contacts that are only on this PC. |  | Minimal / Advanced | `Microsoft.People_8wekyb3d8bbwe` |
| [Mobile Plans](https://support.microsoft.com/en-us/windows/uninstall-or-remove-apps-and-programs-in-windows-4b55f974-2cc6-2d2b-d092-5905080eaf98) *(gone)* | Mobile Plans is gone for your account. Nothing else in Windows needs it. |  | Minimal / Advanced | `Microsoft.OneConnect_8wekyb3d8bbwe` |
| [Movies & TV](https://apps.microsoft.com/detail/9WZDNCRFJ3P2) *(Moderate risk)* | Films that were bought in the Microsoft Store play in this app. **Lost:** Downloaded films and series. |  | none, choose it yourself | `Microsoft.ZuneVideo_8wekyb3d8bbwe` |

### Extra apps from Microsoft

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Microsoft Clipchamp](https://apps.microsoft.com/detail/9P1J8S7CCWWT) | The video editor disappears for your account. **Lost:** Projects that are only on this PC. Save them first. | Recording and streaming | Balanced, Laptop, Minimal / Advanced | `Clipchamp.Clipchamp_yxz26nhyzhsrt` |
| [Microsoft 365 Copilot](https://apps.microsoft.com/detail/9WZDNCRD29V9) | Microsoft 365 Copilot is gone for your account. Nothing else in Windows needs it. |  | Balanced, Minimal / Advanced | `Microsoft.MicrosoftOfficeHub_8wekyb3d8bbwe` |
| [Microsoft Copilot](https://apps.microsoft.com/detail/9NHT9RB2F4HD) | The Copilot key and Windows + C open something else. |  | Privacy, Minimal / Advanced | `Microsoft.Copilot_8wekyb3d8bbwe` |
| [Power Automate](https://apps.microsoft.com/detail/9NFTCH6J7FHV) | Flows made with it no longer run on this PC. **Lost:** Flows that are not saved in your account. | Development, WSL and Hyper-V | Minimal / Advanced | `Microsoft.PowerAutomateDesktop_8wekyb3d8bbwe` |
| [Microsoft Family Safety](https://apps.microsoft.com/detail/9PDJDJS743XF) *(Moderate risk)* | You cannot look after your family group in this app. The website keeps working. |  | none, choose it yourself | `MicrosoftCorporationII.MicrosoftFamily_8wekyb3d8bbwe` |
| [Microsoft To Do](https://apps.microsoft.com/detail/9NBLGGH5R558) | Reminders from To Do no longer appear on this PC. The lists stay in your account. |  | none, choose it yourself | `Microsoft.Todos_8wekyb3d8bbwe` |
| [Phone Link](https://apps.microsoft.com/detail/9NMPJ99VJBWV) | Your phone is no longer connected with this PC. | Bluetooth | none, choose it yourself | `Microsoft.YourPhone_8wekyb3d8bbwe` |
| [Outlook (new)](https://apps.microsoft.com/detail/9NRX63209R7B) *(Moderate risk)* | You need another program for mail and calendar. **Lost:** Settings and mail that are only on this PC. |  | none, choose it yourself | `Microsoft.OutlookForWindows_8wekyb3d8bbwe` |
| [Microsoft Teams](https://apps.microsoft.com/detail/XP8BT8DW290MPQ) *(Moderate risk)* | Meeting links open in the browser. | Microsoft Teams | none, choose it yourself | `MSTeams_8wekyb3d8bbwe` |

Way back: Install it again.

## Startup

### Opens when you sign in

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Epic Games Launcher](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. Updates of games wait until you open it. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `EpicGamesLauncher` |
| [EA app](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. Updates of games wait until you open it. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `EADM`, `EADesktop`, `EA Desktop` |
| [GOG Galaxy](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. Updates of games wait until you open it. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `GalaxyClient`, `GogGalaxy` |
| [Ubisoft Connect](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. Updates of games wait until you open it. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Ubisoft Connect`, `Ubisoft Game Launcher` |
| [Battle.net](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. Updates of games wait until you open it. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Battle.net` |
| [Spotify](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Spotify` |
| [Steam](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. Updates of games wait until you open it, and friends see you offline. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Steam` |
| [Discord](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. You get no messages and calls until you open it. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `Discord` |
| [Riot Client](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. Riot Vanguard is a separate entry, and RemedyOS never changes that one. |  | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `RiotClient` |
| [Microsoft Edge](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. Edge opens a moment later the first time. |  | Balanced, Competitive Gaming, Laptop, Privacy, Minimal / Advanced | `MicrosoftEdgeAutoLaunch_*` |
| [OneDrive](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) *(Moderate risk)* | This stops the app opening automatically. You can still open it yourself. Files are not synced until you open it, so this PC and your other devices can have different versions. | OneDrive and file sync | none, choose it yourself | `OneDrive` |
| [Microsoft Teams](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. You get no messages and calls until you open it. | Microsoft Teams | Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `MSTeams_8wekyb3d8bbwe` |
| [Microsoft Copilot](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. |  | Balanced, Competitive Gaming, Laptop, Privacy, Minimal / Advanced | `Microsoft.Copilot_8wekyb3d8bbwe` |
| [Phone Link](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. Messages from your phone do not appear until you open it. | Bluetooth | none, choose it yourself | `Microsoft.YourPhone_8wekyb3d8bbwe` |
| [Xbox app](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. Game Pass keeps working. Updates of games can wait until you open it. | Game Pass and Xbox | none, choose it yourself | `Microsoft.GamingApp_8wekyb3d8bbwe` |
| [Spotify (from the Store)](https://support.microsoft.com/en-us/windows/configure-startup-applications-in-windows-115a420a-0bff-4a6f-90e0-1934c844e473) | This stops the app opening automatically. You can still open it yourself. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Minimal / Advanced | `SpotifyAB.SpotifyMusic_zpdnekdrzrea0` |

Way back: Switch it on again.

## Services

### Background work of Windows

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Downloaded Maps Manager](https://learn.microsoft.com/en-us/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server) | Nothing as long as no app uses downloaded maps. An app that needs it starts it by itself. |  | Minimal / Advanced | `MapsBroker` |
| [Print Spooler](https://learn.microsoft.com/en-us/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server) *(High risk)* | No printing at all, and no printer is shown, until you switch it back. | Printing and scanning | none, choose it yourself | `Spooler` |

Way back: Restore the start type.

## Scheduled tasks

### Background work of Windows

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Customer Experience: Consolidator](https://learn.microsoft.com/en-us/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration) | Microsoft gets no usage data from this program. |  | Privacy, Minimal / Advanced | `\Microsoft\Windows\Customer Experience Improvement Program\Consolidator` |
| [Disk diagnostic data](https://learn.microsoft.com/en-us/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration) | Microsoft gets no disk information from this program. Windows still checks the health of your drives. |  | Privacy, Minimal / Advanced | `\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector` |
| [Maps notifications](https://learn.microsoft.com/en-us/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration) | The Maps app shows no messages by itself. |  | Competitive Gaming, Minimal / Advanced | `\Microsoft\Windows\Maps\MapsToastTask` |
| [Xbox cloud saves](https://learn.microsoft.com/en-us/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration) | Saved games of Game Pass and the Microsoft Store can be missing on another PC or an Xbox. | Game Pass and Xbox | none, choose it yourself | `\Microsoft\XblGameSave\XblGameSaveTask` |

Way back: Switch it on again.

## Windows features

### Old parts of Windows

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [SMB 1.0 file sharing](https://learn.microsoft.com/en-us/windows-server/storage/file-server/troubleshoot/detect-enable-and-disable-smbv1-v2-v3) *(Moderate risk)* | Very old network drives, printers and PCs with Windows XP can no longer be reached. |  | none, choose it yourself | `SMB1Protocol` |
| [Windows PowerShell 2.0](https://support.microsoft.com/en-us/topic/powershell-2-0-removal-from-windows-fe6d1edc-2ed2-4c33-b297-afe82a64200a) *(Moderate risk)* | Scripts that ask for exactly version 2 no longer run. | Development, WSL and Hyper-V | none, choose it yourself | `MicrosoftWindowsPowerShellV2Root` |
| [Work Folders client](https://learn.microsoft.com/en-us/windows-server/storage/work-folders/work-folders-overview) *(Moderate risk)* | Work Folders of a company no longer sync. | OneDrive and file sync | none, choose it yourself | `WorkFolders-Client` |

Way back: Switch it on again, then restart.

## Settings

Each of these is a tweak too, with the exact values and the evidence in [TWEAKS.md](TWEAKS.md). It is the same saved original, whichever page you use.

### Suggestions and advertisements

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Turn off suggestions and tips](https://support.microsoft.com/en-us/windows/general-privacy-settings-in-windows-7c7f6a09-cebd-5589-c376-7f505e5bf65a) | New features of Windows are no longer pointed out to you. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Privacy, Minimal / Advanced | tweak `no-windows-suggestions` |
| [No reminders to finish setting up](https://support.microsoft.com/en-us/windows/general-privacy-settings-in-windows-7c7f6a09-cebd-5589-c376-7f505e5bf65a) | None known. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Privacy, Minimal / Advanced | tweak `no-setup-reminders` |
| [No tips on the lock screen](https://support.microsoft.com/en-us/windows/general-privacy-settings-in-windows-7c7f6a09-cebd-5589-c376-7f505e5bf65a) | None known. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Privacy, Minimal / Advanced | tweak `no-lock-screen-tips` |
| [Keep Start free of tips and account messages](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11) *(Windows 11)* | Start no longer warns when the backup of your account is not complete. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Privacy, Minimal / Advanced | tweak `no-start-tips` |
| [No messages from OneDrive in File Explorer](https://support.microsoft.com/en-us/windows/file-explorer-in-windows-ef370130-1cca-9dc5-e0df-2f7416fe1cb1) | Useful messages of OneDrive or another sync provider do not appear there either. Their own icon still shows them. |  | Safe Essentials, Balanced, Competitive Gaming, Laptop, Privacy, Minimal / Advanced | tweak `no-explorer-ads` |
| [No daily pictures and news in search](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-search) | None known. |  | Balanced, Competitive Gaming, Privacy, Minimal / Advanced | tweak `no-search-highlights` |
| [No apps and advertisements chosen by Microsoft](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-experience) | None known. |  | Balanced, Minimal / Advanced | tweak `no-consumer-content` |
| [Stop feedback requests](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services) | None known. |  | Balanced, Privacy, Minimal / Advanced | tweak `no-feedback-requests` |

### Personalization

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Turn off the advertising ID](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services) | Advertisements stay, they are only less personal. |  | Balanced, Privacy, Minimal / Advanced | tweak `no-advertising-id` |
| [Turn off tailored experiences](https://support.microsoft.com/en-us/windows/general-privacy-settings-in-windows-7c7f6a09-cebd-5589-c376-7f505e5bf65a) | None known. |  | Balanced, Privacy, Minimal / Advanced | tweak `no-tailored-experiences` |
| [Stop tracking which apps you start](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services) | Start and search no longer put the apps you use most first, and the Run dialog forgets its list. |  | Privacy, Minimal / Advanced | tweak `no-app-launch-tracking` |
| [Hide your language list from websites](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services) | Some websites open in the wrong language. |  | Privacy, Minimal / Advanced | tweak `no-language-list` |
| [Turn off activity history](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy) | "Continue on this PC" from your phone no longer works. |  | Privacy, Minimal / Advanced | tweak `no-activity-history` |
| [Stop collecting typing and handwriting](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services) | Suggestions while typing and the recognition of handwriting no longer learn your words. |  | Privacy | tweak `no-typing-history` |
| [Turn off online speech recognition](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services) | Dictation with Windows + H and apps that use Microsoft's online speech service stop working. | Accessibility | Privacy | tweak `no-online-speech` |
| [Search only on this PC](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-search) | Files that are only in the cloud are not found from Start. |  | Privacy | tweak `no-cloud-search` |
| [Keep the clipboard on this PC](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy) | Copying on the phone and pasting on the PC no longer works. |  | none, choose it yourself | tweak `no-clipboard-sync` |
| [Turn off location for everyone](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-system) | Find my device, the weather for your place, automatic time zone, maps and lists of Wi-Fi networks in some programs stop working. |  | none, choose it yourself | tweak `no-location` |

### Windows diagnostics

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Send only required diagnostic data](https://learn.microsoft.com/en-us/windows/privacy/configure-windows-diagnostic-data-in-your-organization) | The Windows Insider Program is not possible, and Microsoft gets less detail when something breaks. |  | Balanced, Privacy, Minimal / Advanced | tweak `required-diagnostics-only` |
| [Send no samples of your typing](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-textinput) | None known. |  | Privacy, Minimal / Advanced | tweak `no-typing-diagnostics` |
| [Send no logs and memory dumps](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-system) *(Windows 11)* | Rare problems with your PC are harder to solve for Microsoft. |  | Privacy, Minimal / Advanced | tweak `no-diagnostic-dumps` |

### Usage reports of apps

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Edge sends only required diagnostic data](https://learn.microsoft.com/en-us/deployedge/microsoft-edge-browser-policies/diagnosticdata) | Edge says that some settings are managed, and you cannot change this one in Edge while it is on. |  | Privacy, Minimal / Advanced | tweak `edge-required-data` |
| [Visual Studio Code sends no usage data](https://code.visualstudio.com/docs/enterprise/telemetry) | You cannot change this one in Visual Studio Code while it is on. Extensions of other makers may still send data of their own. |  | Privacy, Minimal / Advanced | tweak `vscode-no-usage-data` |

### Background work of Windows

| What | What stops working | Stays when you use | Proposed by | Exactly |
| --- | --- | --- | --- | --- |
| [Start Microsoft Edge only when you open it](https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/startupboostenabled) | Edge opens a moment later the first time, and web apps get no notifications while it is closed. Edge then says that some settings are managed. |  | Competitive Gaming, Minimal / Advanced | tweak `no-edge-background` |
| [Turn off widgets](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-newsandinterests) *(Windows 11)* | No weather in the taskbar, no widgets. |  | Minimal / Advanced | tweak `no-widgets` |
| [Turn off background recording](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-applicationmanagement) | "Record what happened" no longer has anything to save. | Recording and streaming | none, choose it yourself | tweak `no-background-recording` |
| [Stop Store apps in the background](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy) *(Moderate risk)* | Messages, mail, alarms and Phone Link arrive late or not at all. Windows search may not work as expected. | Apps from the Microsoft Store | none, choose it yourself | tweak `no-background-apps` |

Way back: Restore the value.
