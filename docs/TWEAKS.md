# All tweaks

Made from the catalog in the app by `build\New-TweakList.ps1`. Do not edit it by hand.

There are 73. None of them makes a promise. Class **A** means that the maker documents what the setting does, which is no
proof of more speed. Class **B** means that a benefit was measured and can be repeated. Class **C** means that it depends
on the PC, or that nobody has shown one. What was looked at and left out is in [TWEAK-CATALOG.md](TWEAK-CATALOG.md).

## CPU and power

### Let the CPU rest between frames

Lowers the minimum processor state to 5% while plugged in. Cores that have nothing to do slow down, which leaves more heat and power for the ones that are busy.

- **How:** Sets PROCTHROTTLEMIN to 5 in a copy of your power plan. It is the lowest clock Windows may ask for, not a limit: under load the processor still goes as fast as it can.
- **Expect:** Less heat, and higher sustained clocks on laptops that are limited by temperature.
- **Downside:** The very first moment after a pause can be a little slower.
- **Evidence:** B, measured. 5-16% higher average in 4 of 4 synthetic runs on one laptop (GIGABYTE G6 KF), together with p-cores-awake. Not measured in a real game.
- **Risk:** Low · **Profiles:** Balanced, Gaming, Competitive, Performance · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-minperformance)
- **Id:** `cpu-idle`

### Keep the fast P-cores awake

Stops Windows from parking the performance cores of Intel hybrid CPUs while plugged in. AMD CPUs are left alone, because some Ryzen X3D chips need core parking to pick the right cores for games.

- **How:** Sets CPMINCORES for efficiency class 1, the P-cores, to 100. Windows then never parks them. E-cores keep their own setting.
- **Expect:** Fewer delays when a sleeping core has to wake up. Uses slightly more power.
- **Downside:** More power use and heat while the PC does little.
- **Evidence:** C, depends on the PC. No clear gain when tested alone.
- **Risk:** Low · **Profiles:** Gaming, Competitive, Performance · needs administrator rights · tested in the sandbox and simulated
- **Only for:** an Intel processor with P-cores and E-cores
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-core-parking-cpmincores)
- **Id:** `p-cores-awake`

### Turn off power saving on the graphics card link

Sets PCI Express link state power management to Off while plugged in, the same value the Windows High performance plan uses.

- **How:** Sets ASPM to 0 in a copy of your power plan. The link between processor and graphics card then never enters the L0s or L1 sleep states.
- **Expect:** Avoids the small delay when the link wakes up. Uses slightly more power.
- **Downside:** A few watts more while idle.
- **Evidence:** C, depends on the PC. Documented setting. The effect on games was not measured.
- **Risk:** Low · **Profiles:** Gaming, Competitive, Performance · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/pci-express-settings-link-state-power-management)
- **Id:** `pcie-full-speed`

### Favor the active program over background services

Sets processor scheduling to Programs. Windows already does this by default, so it only changes PCs that were switched to Background services.

- **How:** Win32PrioritySeparation = 38 (0x26): short, variable turns, three times as long for the program in front. The value 2 means the same on Windows for PCs and is left alone.
- **Expect:** The window you use gets longer turns on the CPU.
- **Downside:** None known on a PC you sit in front of.
- **Evidence:** A, documented. Microsoft describes the setting. The effect on FPS was not measured.
- **Risk:** Low · **Profiles:** Balanced, Gaming, Competitive, Performance · needs administrator rights · works after a restart · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/archive/blogs/embedded/master-your-quantum)
- **Id:** `game-first`

### Prefer speed over saving power while plugged in

Tells the processor to raise its clock at once instead of waiting whether the work goes on. The Windows High performance plan does the same.

- **How:** Sets PERFEPP and PERFEPP1 to 0 in a copy of your power plan. The processor itself decides on its clock and uses this number, from 0 (speed) to 100 (energy), as a hint.
- **Expect:** Quicker reaction to short bursts of work on PCs with good cooling.
- **Downside:** More heat and louder fans. On a thin laptop the extra heat can make long games slower instead of faster, so compare before and after.
- **Evidence:** C, depends on the PC. Microsoft documents the setting. The effect depends on the processor and its cooling, and was not measured here.
- **Risk:** Low · **Profiles:** Performance · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfenergypreference)
- **Id:** `prefer-speed`

### Do not go to sleep while plugged in

The PC stays on during long downloads, updates of games and streaming. The screen still turns off.

- **How:** Sets STANDBYIDLE to 0 (never) for the plugged-in state in a copy of your power plan.
- **Expect:** Downloads no longer stop because nobody touched the mouse.
- **Downside:** Uses energy all the time when you forget to turn the PC off.
- **Evidence:** A, documented. Microsoft documents the setting.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/sleep-settings-sleep-idle-timeout)
- **Id:** `stay-awake-plugged-in`

### Shut down completely

Turns off fast startup. Shutting down then ends Windows and all drivers, instead of saving a part of them to the drive for the next start. Same as the switch in the Control Panel.

- **How:** HiberbootEnabled = 0. A fast startup restores the kernel session from the hibernation file, so drivers are not started anew.
- **Expect:** Problems that come back after every shutdown can disappear, and a second operating system can use the drive.
- **Downside:** Starting the PC takes some seconds longer.
- **Evidence:** A, documented. Microsoft documents how fast startup works. It is no speed gain; starting gets slower.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/drivers/kernel/distinguishing-fast-startup-from-wake-from-hibernation)
- **Id:** `no-fast-startup`

## Battery

### Prefer saving power on battery

Tells the processor to raise its clock later and less while on battery.

- **How:** Sets PERFEPP and PERFEPP1 to 70 for battery in a copy of your power plan. Higher values, which save more, are left alone.
- **Expect:** Longer time on battery. How much depends on what you do.
- **Downside:** Programs open and react more slowly on battery.
- **Evidence:** C, depends on the PC. Microsoft documents the setting. The gain was not measured here.
- **Risk:** Low · **Profiles:** Battery Saver · needs administrator rights · tested in the sandbox and simulated
- **Only for:** a PC with a battery
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfenergypreference)
- **Id:** `battery-efficient-cpu`

### No processor boost on battery

The processor stays at its normal clock while on battery. Boost clocks need far more power for each piece of work.

- **How:** Sets PERFBOOSTMODE to 0 (disabled) for battery in a copy of your power plan. No voltage, clock table or firmware is touched.
- **Expect:** Longer time on battery, a cooler and quieter laptop.
- **Downside:** Clearly slower on battery, most of all in games. Plugged in nothing changes.
- **Evidence:** C, depends on the PC. Microsoft documents the setting. The gain was not measured here.
- **Risk:** Low · **Profiles:** Battery Saver · needs administrator rights · tested in the sandbox and simulated
- **Only for:** a PC with a battery
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfboostmode)
- **Id:** `battery-no-boost`

### Let the graphics card link sleep on battery

Sets PCI Express link state power management to Maximum power savings while on battery.

- **How:** Sets ASPM to 2 for battery in a copy of your power plan. The link may then use the L1 state, which saves more and wakes up a little slower than L0s.
- **Expect:** A little less power use while idle.
- **Downside:** A few devices with bad drivers do not wake up properly. Restore it if Wi-Fi or a card disappears.
- **Evidence:** C, depends on the PC. Microsoft documents the setting. The gain depends on the devices and was not measured here.
- **Risk:** Low · **Profiles:** Battery Saver · needs administrator rights · tested in the sandbox and simulated
- **Only for:** a PC with a battery
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/pci-express-settings-link-state-power-management)
- **Id:** `battery-link-saving`

### Turn the screen off after 3 minutes on battery

The screen is one of the biggest consumers in a laptop. Shorter times that you chose yourself are left alone.

- **How:** Sets VIDEOIDLE to 180 seconds for battery in a copy of your power plan.
- **Expect:** Saves power whenever you walk away.
- **Downside:** The screen goes dark while you read something long. Videos keep it on.
- **Evidence:** A, documented. Microsoft documents the setting.
- **Risk:** Low · **Profiles:** Battery Saver · needs administrator rights · tested in the sandbox and simulated
- **Only for:** a PC with a battery
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/display-settings-display-idle-timeout)
- **Id:** `battery-screen-off`

### Sleep after 10 minutes on battery

Shorter times that you chose yourself are left alone.

- **How:** Sets STANDBYIDLE to 600 seconds for battery in a copy of your power plan.
- **Expect:** A forgotten laptop does not run empty.
- **Downside:** Downloads stop when the PC goes to sleep.
- **Evidence:** A, documented. Microsoft documents the setting.
- **Risk:** Low · **Profiles:** Battery Saver · needs administrator rights · tested in the sandbox and simulated
- **Only for:** a PC with a battery
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/sleep-settings-sleep-idle-timeout)
- **Id:** `battery-sleep-soon`

### Turn on energy saver at 30%

Windows then dims the screen and holds back work in the background earlier. A higher threshold that you chose yourself is left alone.

- **How:** Sets ESBATTTHRESHOLD to 30 for battery in a copy of your power plan.
- **Expect:** Longer time on the last third of the battery.
- **Downside:** Mail, synchronization and some notifications wait while energy saver is on.
- **Evidence:** A, documented. Microsoft documents the setting.
- **Risk:** Low · **Profiles:** Battery Saver · needs administrator rights · tested in the sandbox and simulated
- **Only for:** a PC with a battery
- **Source:** [learn.microsoft.com (1)](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/energy-saver-settings), [learn.microsoft.com (2)](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-power)
- **Id:** `battery-saver-earlier`

### Do not wake up by itself on battery

Scheduled work no longer wakes the laptop in your bag.

- **How:** Sets RTCWAKE to 0 for battery in a copy of your power plan. The power button and the lid still wake the PC.
- **Expect:** No empty battery in the morning.
- **Downside:** Alarms and tasks that should wake the PC wait until you do.
- **Evidence:** A, documented. Microsoft documents the setting.
- **Risk:** Low · **Profiles:** Battery Saver · needs administrator rights · tested in the sandbox and simulated
- **Only for:** a PC with a battery
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/sleep-settings-automatically-wake-for-tasks)
- **Id:** `battery-no-wake`

## Games

### Run on the fast graphics card

Sets the Windows graphics preference for this game to High performance. Same as Settings > System > Display > Graphics.

- **How:** Writes GpuPreference=2 for the program file into UserGpuPreferences. DirectX then lists the fast card first when the game asks. Other options in the same value stay.
- **Expect:** Large if the game was using the built-in graphics. None if it already used the fast card.
- **Downside:** More power use on battery.
- **Evidence:** A, documented. Uses the preference that Windows Settings writes.
- **Risk:** Low · **Profiles:** Gaming, Competitive, Performance · tested on a real PC, in the sandbox and simulated
- **Only for:** two graphics chips
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_6/nf-dxgi1_6-idxgifactory6-enumadapterbygpupreference)
- **Id:** `use-fast-gpu`

### Turn off background recording

Stops Xbox Game Bar from recording all the time so that you can save what just happened. Recording on purpose still works.

- **How:** HistoricalCaptureEnabled = 0. The Game Bar service stops encoding video all the time.
- **Expect:** Frees the video encoder and some memory, only if background recording was on.
- **Downside:** "Record what happened" no longer has anything to save.
- **Evidence:** C, depends on the PC. Microsoft documents the recording feature. Its cost was not measured here.
- **Risk:** Low · **Profiles:** Gaming, Competitive, Performance, Minimal · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKLM\SOFTWARE\Policies\Microsoft\Windows\GameDVR\AllowGameDVR`
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-applicationmanagement)
- **Id:** `no-background-recording`

### Turn on Game Mode

Turns on Windows Game Mode. It is on by default, so this only changes PCs where it was switched off.

- **How:** AutoGameModeEnabled = 1, the value behind the switch in Settings > Gaming > Game Mode.
- **Expect:** While a game runs, Windows Update does not install drivers or ask to restart.
- **Downside:** None known. If one game runs worse with it, switch it off again for a comparison.
- **Evidence:** A, documented. Microsoft describes what it does and says any FPS effect depends on the game and PC. Not measured here.
- **Risk:** Low · **Profiles:** Balanced, Gaming, Competitive, Performance · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [support.xbox.com](https://support.xbox.com/en-GB/help/games-apps/game-setup-and-play/use-game-mode-gaming-on-pc)
- **Id:** `game-mode`

### No sticky keys question in the middle of a game

Pressing Shift five times no longer opens the question about sticky keys, and holding keys no longer turns on filter or toggle keys. The features themselves stay available in Settings > Accessibility.

- **How:** Clears one bit, HOTKEYACTIVE (4), in the Flags of StickyKeys, FilterKeys and ToggleKeys. All other bits stay as they are.
- **Expect:** Games that use Shift a lot are no longer interrupted.
- **Downside:** If you use these features, you have to turn them on in Settings instead of with the keyboard.
- **Evidence:** A, documented. Microsoft documents the bit. It is comfort, not speed.
- **Risk:** Low · **Profiles:** Gaming, Competitive, Performance · works after signing out · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-stickykeys)
- **Id:** `no-shift-popups`

### Move the pointer the same distance at any speed

Turns off "Enhance pointer precision". The same movement of the hand then always moves the pointer equally far.

- **How:** MouseSpeed, MouseThreshold1 and MouseThreshold2 = 0, the three numbers of SPI_SETMOUSE. Games that read the mouse directly (raw input) never had this acceleration.
- **Expect:** Aiming is easier to learn in games that use the Windows pointer.
- **Downside:** The pointer feels different on the desktop, and a touchpad may feel slow. Give it some days.
- **Evidence:** A, documented. Microsoft documents the numbers. Nothing gets faster; it is a matter of taste and practice.
- **Risk:** Low · **Profiles:** Competitive · works after signing out · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com (1)](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfoa), [learn.microsoft.com (2)](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-mouse_event)
- **Id:** `steady-mouse`

### Keep the controller button for the game

The Xbox button of a controller no longer opens Game Bar. Windows + G still does.

- **How:** UseNexusForGameBarEnabled = 0 for your account.
- **Expect:** No overlay by accident.
- **Downside:** Game Bar needs the keyboard.
- **Evidence:** A, documented. Microsoft lists this exact value.
- **Risk:** Low · **Profiles:** none, choose it yourself · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11)
- **Id:** `no-controller-game-bar`

## Graphics

### Turn on hardware-accelerated GPU scheduling

The graphics card plans its own work instead of the CPU. NVIDIA needs it for DLSS Frame Generation. Same as the switch in Settings > System > Display > Graphics.

- **How:** HwSchMode = 2. A scheduling processor on the graphics card takes over work that a high-priority thread did before.
- **Expect:** Little or none by itself. Needed for some newer graphics features.
- **Downside:** A few games and recording programs have had trouble with it. Uses some more video memory.
- **Evidence:** C, depends on the PC. Microsoft says most users should not notice a significant change. Microsoft documents the switch, not the value it writes. Not measured here.
- **Risk:** Moderate · **Profiles:** none, choose it yourself · needs administrator rights · works after a restart · tested in the sandbox and simulated
- **Only for:** a graphics driver that supports it
- **Source:** [devblogs.microsoft.com](https://devblogs.microsoft.com/directx/hardware-accelerated-gpu-scheduling/)
- **Id:** `gpu-scheduling`

### Optimizations for windowed games

Older games that run in a window or borderless window use the same modern way to the screen as full-screen games. Same as the switch in Settings > System > Display > Graphics.

- **How:** Writes SwapEffectUpgradeEnable=1 into DirectXUserGlobalSettings. Windows then turns the old blt presentation of DirectX 10 and 11 games into the flip model. Other options in the same value stay.
- **Expect:** Less delay between a click and the picture in DirectX 10 and 11 games that are not in full-screen mode. Nothing changes for DirectX 12 and full-screen games.
- **Downside:** A few old games flicker or have wrong colors. Windows lets you make an exception for one game.
- **Evidence:** A, documented. Microsoft describes the lower delay, and documents the switch but not the value it writes. Not measured here.
- **Risk:** Low · **Profiles:** Gaming, Competitive, Performance · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 22621
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/optimizations-for-windowed-games-in-windows-11-3f006843-2c7e-4ed0-9a5e-f9389e535952)
- **Id:** `windowed-optimizations`

## Background work

### Turn off widgets

Removes the board with news and weather, and the processes behind it.

- **How:** The policy AllowNewsAndInterests = 0. The board uses WebView2, so it brings several browser processes. Current versions of Windows 11 guard this value with a driver (UCPD) and take it only from their own Settings app.
- **Expect:** Some memory and fewer processes, if you had widgets on.
- **Downside:** No weather in the taskbar, no widgets.
- **Evidence:** C, depends on the PC. Microsoft documents what the policy does. The saving depends on the PC and was not measured here.
- **Risk:** Low · **Profiles:** Competitive, Battery Saver, Minimal · needs administrator rights · works after a restart · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 22000
- **Only for:** a Windows without its driver that guards such choices (UCPD). With it, use Settings > Personalization > Taskbar
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-newsandinterests)
- **Id:** `no-widgets`

### Start Microsoft Edge only when you open it

Edge no longer starts with Windows and no longer keeps running after you close it.

- **How:** The Edge policies StartupBoostEnabled and BackgroundModeEnabled = 0. Security and updates of Edge are not touched.
- **Expect:** Less memory in use and a calmer start of Windows, if Edge did run in the background.
- **Downside:** Edge opens a moment later the first time, and web apps get no notifications while it is closed. Edge then says that some settings are managed.
- **Evidence:** A, documented. Microsoft documents both policies. The saving depends on the PC and was not measured here.
- **Risk:** Low · **Profiles:** Competitive, Performance, Battery Saver, Minimal · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com (1)](https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/startupboostenabled), [learn.microsoft.com (2)](https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/backgroundmodeenabled)
- **Id:** `no-edge-background`

### No apps and advertisements chosen by Microsoft

Windows no longer adds apps from partners and suggestions for consumers.

- **How:** The policy DisableWindowsConsumerFeatures = 1.
- **Expect:** Fewer apps that you did not ask for.
- **Downside:** None known.
- **Evidence:** A, documented. Microsoft documents this policy for Enterprise and Education only.
- **Risk:** Low · **Profiles:** Privacy, Minimal · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Only for:** Windows Enterprise or Education
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-experience)
- **Id:** `no-consumer-content`

## Files and network

### Do not send Windows updates to other PCs

Updates still come from Microsoft. This PC only stops passing them on, and stops asking other PCs for them.

- **How:** The policy DODownloadMode = 0: plain download, no peers. Windows Update itself is not touched.
- **Expect:** No upload in the background while you play.
- **Downside:** With several PCs at home, each one downloads the whole update.
- **Evidence:** A, documented. Microsoft documents the modes. How much your PC uploaded is shown in Settings > Windows Update > Delivery Optimization.
- **Risk:** Low · **Profiles:** Competitive, Privacy, Minimal · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-deliveryoptimization)
- **Id:** `no-update-sharing`

### Do not index USB drives

Windows search leaves USB drives and memory cards alone.

- **How:** The policy DisableRemovableDriveIndexing = 1.
- **Expect:** Drives can be removed more often without "This device is currently in use".
- **Downside:** Files on these drives are only found by a slow search, and their folders cannot be part of a library.
- **Evidence:** C, depends on the PC. Microsoft documents the policy. The effect on removing drives was not tested here.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-search)
- **Id:** `no-removable-indexing`

### Allow long file paths

Programs that are ready for it can use paths with more than 260 characters. Helps with mods, source code and deep backups.

- **How:** LongPathsEnabled = 1. It only works for programs that say so in their manifest; all others behave as before.
- **Expect:** No more errors about paths that are too long, in programs that support it.
- **Downside:** Programs that are not ready for it cannot open such files.
- **Evidence:** A, documented. Microsoft documents this exact value.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/win32/fileio/maximum-file-path-limitation)
- **Id:** `long-paths`

### Do nothing when a drive is plugged in

Turns off AutoPlay for all drives and devices. You open them yourself in File Explorer.

- **How:** AutoplayHandlers\DisableAutoplay = 1 for your account.
- **Expect:** A bit safer with drives from other people.
- **Downside:** No window opens when you plug in a camera or a USB drive.
- **Evidence:** A, documented. Microsoft lists this exact value.
- **Risk:** Low · **Profiles:** none, choose it yourself · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer\NoDriveTypeAutoRun`
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common)
- **Id:** `no-autoplay`

## Privacy

### Turn off the advertising ID

Stops apps from using your advertising ID to follow what you do across apps. Same as the switch in Settings > Privacy.

- **How:** AdvertisingInfo\Enabled = 0 for your account. Apps that ask for the ID get an empty one.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Advertisements stay, they are only less personal.
- **Evidence:** A, documented. Writes the same per-user value as the Settings switch. Microsoft's guide documents that switch.
- **Risk:** Low · **Profiles:** Balanced, Gaming, Competitive, Performance, Privacy, Minimal · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKLM\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo\DisabledByGroupPolicy`
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-advertising-id`

### Turn off tailored experiences

Stops Windows from using your diagnostic data to show personal tips, advertisements and recommendations.

- **How:** TailoredExperiencesWithDiagnosticDataEnabled = 0 for your account.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** None known.
- **Evidence:** A, documented. Writes the same value as the switch in Windows Settings. Microsoft documents the switch, not the value.
- **Risk:** Low · **Profiles:** Privacy · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKCU\Software\Policies\Microsoft\Windows\CloudContent\DisableTailoredExperiencesWithDiagnosticData`
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/general-privacy-settings-in-windows-7c7f6a09-cebd-5589-c376-7f505e5bf65a)
- **Id:** `no-tailored-experiences`

### Turn off suggestions and tips

Stops suggested apps in Start, suggested content in Settings, tips, and apps that Windows installs without asking. Existing apps stay.

- **How:** Nine switches of the ContentDeliveryManager for your account, each set to 0.
- **Expect:** Fewer advertisements. Does not change performance.
- **Downside:** New features of Windows are no longer pointed out to you.
- **Evidence:** A, documented. Writes the same values as several switches in Windows Settings. Microsoft documents the switches, not the values.
- **Risk:** Low · **Profiles:** Privacy, Minimal · tested on a real PC, in the sandbox and simulated
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/general-privacy-settings-in-windows-7c7f6a09-cebd-5589-c376-7f505e5bf65a)
- **Id:** `no-windows-suggestions`

### Stop tracking which apps you start

Windows no longer uses the apps you start to sort Start and search. The Run dialog also stops remembering what you typed.

- **How:** Start_TrackProgs = 0 for your account.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Start and search no longer put the apps you use most first, and the Run dialog forgets its list.
- **Evidence:** A, documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** Privacy · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKCU\Software\Policies\Microsoft\Windows\EdgeUI\DisableMFUTracking`
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-app-launch-tracking`

### Hide your language list from websites

Websites can no longer read your list of languages from Windows. Some may open in another language.

- **How:** HttpAcceptLanguageOptOut = 1 for your account.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Some websites open in the wrong language.
- **Evidence:** A, documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** Privacy · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-language-list`

### Turn off online speech recognition

Your voice is not sent to Microsoft for recognition. Dictation with Windows + H stops working.

- **How:** OnlineSpeechPrivacy\HasAccepted = 0 for your account. Speech recognition on the PC itself keeps working.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Dictation with Windows + H and apps that use Microsoft's online speech service stop working.
- **Evidence:** A, documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** Privacy · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKLM\SOFTWARE\Policies\Microsoft\InputPersonalization\AllowInputPersonalization`
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-online-speech`

### Stop collecting typing and handwriting

Windows no longer builds a personal dictionary from what you type and write. Word suggestions get less personal.

- **How:** RestrictImplicitTextCollection and RestrictImplicitInkCollection = 1 for your account.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Suggestions while typing and the recognition of handwriting no longer learn your words.
- **Evidence:** A, documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** Privacy · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-typing-history`

### Stop feedback requests

Windows no longer asks for your opinion.

- **How:** Sets the allowed number of requests per period to 0 for your account.
- **Expect:** Fewer interruptions. Does not change performance.
- **Downside:** None known.
- **Evidence:** A, documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** Privacy, Minimal · tested on a real PC, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\DoNotShowFeedbackNotifications`
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-feedback-requests`

### Send only required diagnostic data

Limits diagnostic data to what Microsoft calls required. Windows Update keeps working. Settings then says that some options are managed.

- **How:** The policy AllowTelemetry = 1. Level 1 is what Windows needs to stay safe, up to date and working.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** The Windows Insider Program is not possible, and Microsoft gets less detail when something breaks.
- **Evidence:** A, documented. Microsoft documents level 1 as required data. Lower than that is only possible in Enterprise and Education editions.
- **Risk:** Low · **Profiles:** Privacy · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Only for:** a Windows that is not an Insider version
- **Source:** [learn.microsoft.com (1)](https://learn.microsoft.com/en-us/windows/privacy/configure-windows-diagnostic-data-in-your-organization), [learn.microsoft.com (2)](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `required-diagnostics-only`

### Turn off activity history

Windows no longer stores or uploads which apps and files you used.

- **How:** Three policies: EnableActivityFeed, PublishUserActivities and UploadUserActivities = 0.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** "Continue on this PC" from your phone no longer works.
- **Evidence:** A, documented. Microsoft documents these three policies for Pro, Enterprise and Education. Home may ignore them.
- **Risk:** Low · **Profiles:** Privacy · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy)
- **Id:** `no-activity-history`

### Keep web results out of Windows search

Searching from Start and the taskbar only looks on this PC.

- **How:** The policy ConnectedSearchUseWeb = 0.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** No quick answers from the web in Start.
- **Evidence:** A, documented. Microsoft documents this policy for Enterprise and Education only.
- **Risk:** Low · **Profiles:** Privacy, Minimal · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Only for:** Windows Enterprise or Education
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-search)
- **Id:** `no-web-search`

### Stop Store apps in the background

Store apps may no longer run while closed. Messages, mail, alarms and Phone Link then arrive late or not at all. Classic programs are not affected.

- **How:** The policy LetAppsRunInBackground = 2 (force deny) for every Store app.
- **Expect:** Less background work, only if you have Store apps that do any.
- **Downside:** Messages, mail, alarms and Phone Link arrive late or not at all. Windows search may not work as expected.
- **Evidence:** C, depends on the PC. Microsoft documents the policy, and warns that Windows search may not work as expected. The gain was not measured here.
- **Risk:** Moderate · **Profiles:** none, choose it yourself · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy)
- **Id:** `no-background-apps`

### No reminders to finish setting up

Windows no longer covers the screen after an update to offer Microsoft 365, OneDrive or Edge.

- **How:** ScoobeSystemSettingEnabled = 0 for your account.
- **Expect:** Fewer interruptions. Does not change performance.
- **Downside:** None known.
- **Evidence:** A, documented. Writes the same value as the switch in Windows Settings. Microsoft documents the switch, not the value.
- **Risk:** Low · **Profiles:** Privacy, Minimal · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/general-privacy-settings-in-windows-7c7f6a09-cebd-5589-c376-7f505e5bf65a)
- **Id:** `no-setup-reminders`

### No tips on the lock screen

Removes fun facts, tips and tricks from the lock screen. The picture stays.

- **How:** RotatingLockScreenOverlayEnabled and SubscribedContent-338387Enabled = 0 for your account.
- **Expect:** Fewer advertisements. Does not change performance.
- **Downside:** None known.
- **Evidence:** A, documented. Writes the same value as the switch in Windows Settings. Microsoft documents the switch, not the value.
- **Risk:** Low · **Profiles:** Privacy, Minimal · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKCU\Software\Policies\Microsoft\Windows\CloudContent\DisableWindowsSpotlightFeatures`
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/general-privacy-settings-in-windows-7c7f6a09-cebd-5589-c376-7f505e5bf65a)
- **Id:** `no-lock-screen-tips`

### No daily pictures and news in search

The search box and the search window no longer show pictures and links that change every day.

- **How:** The policy EnableDynamicContentInWSB = 0.
- **Expect:** Less traffic and a calmer search window.
- **Downside:** None known.
- **Evidence:** A, documented. Microsoft documents this policy.
- **Risk:** Low · **Profiles:** Privacy, Minimal · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-search)
- **Id:** `no-search-highlights`

### Search only on this PC

Windows search no longer looks into OneDrive, Outlook and other accounts in the cloud, and no longer uses your location.

- **How:** The policies AllowCloudSearch and AllowSearchToUseLocation = 0.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Files that are only in the cloud are not found from Start.
- **Evidence:** A, documented. Microsoft documents both policies.
- **Risk:** Low · **Profiles:** Privacy · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com (1)](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-search), [learn.microsoft.com (2)](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-cloud-search`

### Keep the clipboard on this PC

What you copy is not sent to your other devices. The clipboard history with Windows + V keeps working.

- **How:** The policy AllowCrossDeviceClipboard = 0.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Copying on the phone and pasting on the PC no longer works.
- **Evidence:** A, documented. Microsoft documents this policy.
- **Risk:** Low · **Profiles:** Privacy · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy)
- **Id:** `no-clipboard-sync`

### Turn off location for everyone

No app and no part of Windows gets the location of this PC.

- **How:** The policy DisableLocation = 1.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Find my device, the weather for your place, automatic time zone, maps and lists of Wi-Fi networks in some programs stop working.
- **Evidence:** A, documented. Microsoft documents this policy.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com (1)](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-system), [learn.microsoft.com (2)](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-location`

### Send no logs and memory dumps

Even if Microsoft asks for more information about a problem, this PC sends only small reports.

- **How:** The policies LimitDiagnosticLogCollection and LimitDumpCollection = 1. They matter only when optional diagnostic data is on.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Rare problems with your PC are harder to solve for Microsoft.
- **Evidence:** A, documented. Microsoft documents both policies.
- **Risk:** Low · **Profiles:** Privacy · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 22000
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-system)
- **Id:** `no-diagnostic-dumps`

### Apps may not look at other apps

Store apps can no longer see which other programs run and how much they use.

- **How:** The policy LetAppsGetDiagnosticInfo = 2 (force deny).
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Store apps that show the use of the PC, such as some Game Bar widgets, stay empty.
- **Evidence:** A, documented. Microsoft documents this policy.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy)
- **Id:** `no-app-diagnostics`

### Apps do not listen for a voice command

Apps can no longer wait for a word such as "Hey ...", also on the lock screen. You can still talk in games and calls.

- **How:** The policies LetAppsActivateWithVoice and LetAppsActivateWithVoiceAboveLock = 2 (force deny).
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Voice assistants have to be opened by hand.
- **Evidence:** A, documented. Microsoft documents both policies.
- **Risk:** Low · **Profiles:** Privacy · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com (1)](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy), [learn.microsoft.com (2)](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-voice-wake`

### Send no samples of your typing

Microsoft gets no samples of what you type and write to improve its recognition.

- **How:** The policy AllowLinguisticDataCollection = 0. It matters only when optional diagnostic data is on.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** None known.
- **Evidence:** A, documented. Microsoft documents this policy.
- **Risk:** Low · **Profiles:** Privacy · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-textinput)
- **Id:** `no-typing-diagnostics`

### Turn off Remote Assistance

Nobody can be invited to see or control this PC with the old Windows Remote Assistance. Quick Assist and other programs are not affected.

- **How:** fAllowToGetHelp = 0.
- **Expect:** One way less into the PC. Does not change performance.
- **Downside:** Help over msra.exe is not possible.
- **Evidence:** A, documented. Microsoft documents the setting.
- **Risk:** Low · **Profiles:** Privacy · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKLM\SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services\fAllowToGetHelp`
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/desktop/unattend/microsoft-windows-remoteassistance-exe-fallowtogethelp)
- **Id:** `no-remote-assistance`

### No messages from OneDrive in File Explorer

File Explorer shows no banners of sync providers. Microsoft has used them to offer more OneDrive storage.

- **How:** ShowSyncProviderNotifications = 0 for your account. The same as the box Show sync provider notifications in the folder options.
- **Expect:** No offers inside of File Explorer.
- **Downside:** Useful messages of OneDrive or another sync provider do not appear there either. Their own icon still shows them.
- **Evidence:** A, documented. The switch is in the folder options of Windows. Microsoft does not describe the value it writes.
- **Risk:** Low · **Profiles:** Privacy · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/file-explorer-in-windows-ef370130-1cca-9dc5-e0df-2f7416fe1cb1)
- **Id:** `no-explorer-ads`

### Edge sends only required diagnostic data

Microsoft Edge no longer sends optional data about how you use it and which websites you visit.

- **How:** The Edge policy DiagnosticData = 1, for everybody on this PC. Level 1 is what Edge needs to stay safe and up to date.
- **Expect:** Privacy only. Does not change performance. Data that was sent before is not deleted.
- **Downside:** Edge says that some settings are managed, and you cannot change this one in Edge while it is on.
- **Evidence:** A, documented. Microsoft documents this policy for Edge 122 and newer. Off (0) is not recommended by Microsoft, so RemedyOS does not offer it.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights · tested in the sandbox and simulated
- **Only for:** Microsoft Edge 122 or newer
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/deployedge/microsoft-edge-browser-policies/diagnosticdata)
- **Id:** `edge-required-data`

### Visual Studio Code sends no usage data

Visual Studio Code still reports crashes and errors, but no longer how you use it.

- **How:** The Visual Studio Code policy TelemetryLevel = error, for everybody on this PC.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** You cannot change this one in Visual Studio Code while it is on. Extensions of other makers may still send data of their own.
- **Evidence:** A, documented. Microsoft documents this policy for Visual Studio Code 1.99 and newer.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights · tested in the sandbox and simulated
- **Only for:** Visual Studio Code 1.99 or newer
- **Source:** [code.visualstudio.com (1)](https://code.visualstudio.com/docs/enterprise/telemetry), [code.visualstudio.com (2)](https://code.visualstudio.com/docs/enterprise/policies)
- **Id:** `vscode-no-usage-data`

## Windows AI

### Recall may not save pictures of the screen

Recall takes pictures of your screen so that you can search them later. With this it cannot, whatever is chosen in Settings.

- **How:** The policy DisableAIDataAnalysis = 1. Recall only exists on Copilot+ PCs; elsewhere this is a precaution.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Recall cannot find anything any more.
- **Evidence:** A, documented. Microsoft documents this policy for Windows 11 24H2 and newer.
- **Cannot be undone:** Pictures that Recall has already saved are deleted by Windows and cannot come back.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 26100
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowsai)
- **Id:** `no-recall-snapshots`

### Remove Recall from this PC

Windows takes the Recall component away. Restoring the original allows it again, and Windows downloads it when you turn it on.

- **How:** The policy AllowRecallEnablement = 0. Windows itself removes the files at the next restart; RemedyOS deletes nothing.
- **Expect:** Privacy only. Does not change performance.
- **Downside:** Recall is gone until you restore this and turn it on again.
- **Evidence:** A, documented. Microsoft documents this policy for Windows 11 24H2 and newer.
- **Cannot be undone:** Pictures that Recall has already saved are deleted by Windows and cannot come back.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights · works after a restart · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 26100
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowsai)
- **Id:** `no-recall`

### Turn off Click to Do

Windows no longer offers actions for the text and pictures on your screen. Microsoft says the analysis happens on the PC itself.

- **How:** The policy DisableClickToDo = 1.
- **Expect:** Fewer entry points to AI. Does not change performance.
- **Downside:** The menu with Windows + click is gone.
- **Evidence:** A, documented. Microsoft documents this policy. Older builds of Windows 11 24H2 may not know it yet.
- **Risk:** Low · **Profiles:** Privacy, Minimal · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 26100
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowsai)
- **Id:** `no-click-to-do`

### Turn off AI in Paint

Removes Cocreator, Generative fill and Image Creator from Paint. Everything else in Paint stays.

- **How:** The policies DisableCocreator, DisableGenerativeFill and DisableImageCreator = 1.
- **Expect:** Fewer entry points to AI. Does not change performance.
- **Downside:** Paint can no longer make pictures from a description.
- **Evidence:** A, documented. Microsoft documents the three policies.
- **Risk:** Low · **Profiles:** Privacy, Minimal · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 22621
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowsai)
- **Id:** `no-paint-ai`

### Turn off AI in Notepad

Removes Copilot, rewriting and summaries from Notepad.

- **How:** The policy DisableAIFeatures = 1 of Notepad, for versions from 11.2503.16.0.
- **Expect:** Fewer entry points to AI. Does not change performance.
- **Downside:** Notepad can no longer write or shorten text for you.
- **Evidence:** A, documented. Microsoft documents this exact value.
- **Risk:** Low · **Profiles:** Privacy, Minimal · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 22621
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/manage-notepad)
- **Id:** `no-notepad-ai`

### No AI in the search of Settings

Searching in Settings finds names of settings only and does not start an AI model.

- **How:** The policy DisableSettingsAgent = 1.
- **Expect:** Fewer entry points to AI. Does not change performance.
- **Downside:** Settings no longer understands whole sentences.
- **Evidence:** A, documented. Microsoft documents this policy for Enterprise and Education only.
- **Risk:** Low · **Profiles:** Privacy, Minimal · needs administrator rights · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 26100
- **Only for:** Windows Enterprise or Education
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowsai)
- **Id:** `no-settings-agent`

## Start and taskbar

### Keep Start free of tips and account messages

Start no longer shows recommendations for apps and websites, and no messages about your Microsoft account.

- **How:** Start_IrisRecommendations and Start_AccountNotifications = 0 for your account.
- **Expect:** Fewer advertisements. Does not change performance.
- **Downside:** Start no longer warns when the backup of your account is not complete.
- **Evidence:** A, documented. Microsoft lists the first value. The second one is behind the switch next to it in Settings.
- **Risk:** Low · **Profiles:** Privacy, Minimal · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 22621
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11)
- **Id:** `no-start-tips`

### Do not show recently opened files

Start, the lists behind taskbar buttons and File Explorer no longer show which files you opened. The files stay where they are.

- **How:** Start_TrackDocs = 0 for your account.
- **Expect:** Privacy for everyone who sees your screen. Does not change performance.
- **Downside:** You have to open recent files from their folder or program. Windows also forgets the lists it has.
- **Evidence:** A, documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** Privacy · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\NoRecentDocsHistory`
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-recent-files`

### Start button on the left

Moves the taskbar buttons to the left, as in Windows 10.

- **How:** TaskbarAl = 0 for your account.
- **Expect:** A matter of taste.
- **Downside:** None known.
- **Evidence:** A, documented. Microsoft lists this setting.
- **Risk:** Low · **Profiles:** none, choose it yourself · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 22000
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11)
- **Id:** `taskbar-left`

### Hide the Task View button

Windows + Tab still opens it.

- **How:** ShowTaskViewButton = 0 for your account.
- **Expect:** More room in the taskbar.
- **Downside:** Task View needs the keyboard.
- **Evidence:** A, documented. Microsoft lists this setting.
- **Risk:** Low · **Profiles:** Minimal · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Not offered when** a policy decides it already: `HKLM\SOFTWARE\Policies\Microsoft\Windows\Explorer\HideTaskViewButton`
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11)
- **Id:** `no-task-view-button`

### End task from the taskbar

Adds "End task" to the menu of every program in the taskbar. Ends a frozen game without opening Task Manager.

- **How:** TaskbarDeveloperSettings\TaskbarEndTask = 1 for your account.
- **Expect:** A frozen program is gone with two clicks.
- **Downside:** A program that you end this way cannot ask whether to save.
- **Evidence:** A, documented. Microsoft documents the switch, not the value it writes.
- **Risk:** Low · **Profiles:** none, choose it yourself · tested on a virtual PC with a real Windows, in the sandbox and simulated · from Windows build 22631
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/advanced-settings/)
- **Id:** `end-task-button`

## Look and feel

### Turn off transparency

Taskbar, Start and windows get plain colors.

- **How:** EnableTransparency = 0 for your account. The desktop window manager then needs no blur behind these surfaces.
- **Expect:** A little less work for the graphics chip, noticeable at most on weak built-in graphics.
- **Downside:** Windows looks plainer.
- **Evidence:** C, depends on the PC. Microsoft lists this exact value. The gain was not measured here.
- **Risk:** Low · **Profiles:** Battery Saver, Minimal · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common)
- **Id:** `no-transparency`

### No animation when windows open and close

Windows appear and disappear at once when you minimize and maximize them.

- **How:** MinAnimate = 0 for your account, the value behind SPI_SETANIMATION.
- **Expect:** Windows feels quicker. No program runs faster.
- **Downside:** It is harder to see where a window went.
- **Evidence:** A, documented. Microsoft documents the setting.
- **Risk:** Low · **Profiles:** Minimal · works after signing out · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-animationinfo)
- **Id:** `no-window-animation`

### Open submenus sooner

Classic menus wait 0.1 instead of 0.4 seconds before they open a submenu. Shorter times that are already set are left alone.

- **How:** MenuShowDelay = 100 for your account, the value behind SPI_SETMENUSHOWDELAY.
- **Expect:** Menus feel quicker. No program runs faster.
- **Downside:** Submenus open more easily by accident.
- **Evidence:** A, documented. Microsoft documents the setting.
- **Risk:** Low · **Profiles:** Minimal · works after signing out · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfoa)
- **Id:** `quick-menus`

### Dark mode for Windows and apps

Same as the choice in Settings > Personalization > Colors.

- **How:** AppsUseLightTheme and SystemUsesLightTheme = 0 for your account.
- **Expect:** Easier on the eyes in a dark room. Saves power only on OLED screens.
- **Downside:** Some old programs mix dark and light parts.
- **Evidence:** A, documented. Microsoft lists these exact values.
- **Risk:** Low · **Profiles:** none, choose it yourself · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common)
- **Id:** `dark-mode`

### Show file name extensions

File Explorer shows "invoice.pdf.exe" instead of "invoice.pdf". Programs that pretend to be a document are easier to see.

- **How:** HideFileExt = 0 for your account.
- **Expect:** Safer with files from other people.
- **Downside:** You can change the extension by accident when you rename a file. Windows warns you.
- **Evidence:** A, documented. Microsoft documents the switch, not the value it writes.
- **Risk:** Low · **Profiles:** none, choose it yourself · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/common-file-name-extensions-in-windows-da4a4430-8e76-89c5-59f7-1cdbbc75cb01)
- **Id:** `show-file-endings`

### Show hidden files

File Explorer also shows files and folders that programs and Windows mark as hidden, such as AppData. Protected system files stay hidden.

- **How:** Hidden = 1 for your account.
- **Expect:** Settings and saved games of programs are easier to find.
- **Downside:** More things on the screen that are better left alone. Hidden files can be deleted like any other file.
- **Evidence:** A, documented. Microsoft documents the switch, not the value it writes.
- **Risk:** Low · **Profiles:** none, choose it yourself · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/view-hidden-files-and-folders-in-windows-97fbc472-c603-9d90-91d0-1166d1d9f4b5)
- **Id:** `show-hidden-files`

### Open File Explorer at This PC

A new File Explorer window starts with your drives instead of Home with its recently used files.

- **How:** LaunchTo = 1 for your account.
- **Expect:** Drives at once, and nobody next to you sees your recent files.
- **Downside:** Pinned folders and recent files are one click further away.
- **Evidence:** A, documented. Microsoft documents the switch, not the value it writes.
- **Risk:** Low · **Profiles:** none, choose it yourself · tested on a virtual PC with a real Windows, in the sandbox and simulated
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/file-explorer-in-windows-ef370130-1cca-9dc5-e0df-2f7416fe1cb1)
- **Id:** `explorer-this-pc`
