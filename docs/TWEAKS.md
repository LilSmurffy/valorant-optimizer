# All tweaks

Made from the catalog in the app by `build\New-TweakList.ps1`. Do not edit it by hand.

None of them makes a promise. **Measured** means with numbers from a real PC, **Documented** means that the maker
describes the effect, **Unmeasured** means that nobody has shown a gain.

## CPU and power

### Let the CPU rest between frames

Lowers the minimum processor state to 5% while plugged in. Cores that have nothing to do slow down, which leaves more heat and power for the ones that are busy.

- **Expect:** Less heat, and higher sustained clocks on laptops that are limited by temperature.
- **Evidence:** Measured. 5-16% higher average in 4 of 4 synthetic runs on one laptop (GIGABYTE G6 KF), together with p-cores-awake. Not measured in a real game.
- **Risk:** Low · **Profiles:** Balanced, Gaming, Aggressive · needs administrator rights
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-minperformance)
- **Id:** `cpu-idle`

### Keep the fast P-cores awake

Stops Windows from parking the performance cores of Intel hybrid CPUs while plugged in. AMD CPUs are left alone, because some Ryzen X3D chips need core parking to pick the right cores for games.

- **Expect:** Fewer delays when a sleeping core has to wake up. Uses slightly more power.
- **Evidence:** Unmeasured. No clear gain when tested alone.
- **Risk:** Low · **Profiles:** Gaming, Aggressive · needs administrator rights
- **Only for:** an Intel processor with P-cores and E-cores
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-core-parking-cpmincores)
- **Id:** `p-cores-awake`

### Turn off power saving on the graphics card link

Sets PCI Express link state power management to Off while plugged in, the same value the Windows High performance plan uses.

- **Expect:** Avoids the small delay when the link wakes up. Uses slightly more power.
- **Evidence:** Unmeasured. Documented setting. The effect on games was not measured.
- **Risk:** Low · **Profiles:** Gaming, Aggressive · needs administrator rights
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/pci-express-settings-link-state-power-management)
- **Id:** `pcie-full-speed`

### Favor the active program over background services

Sets processor scheduling to Programs. Windows already does this by default, so it only changes PCs that were switched to Background services.

- **Expect:** The window you use gets longer turns on the CPU.
- **Evidence:** Documented. Microsoft describes the setting. The effect on FPS was not measured.
- **Risk:** Low · **Profiles:** Balanced, Gaming, Aggressive · needs administrator rights · works after a restart
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/archive/blogs/embedded/master-your-quantum)
- **Id:** `game-first`

## Games

### Run on the fast graphics card

Sets the Windows graphics preference for this game to High performance. Same as Settings > System > Display > Graphics.

- **Expect:** Large if the game was using the built-in graphics. None if it already used the fast card.
- **Evidence:** Documented. Uses the preference that Windows Settings writes.
- **Risk:** Low · **Profiles:** Gaming, Aggressive
- **Only for:** two graphics chips
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_6/nf-dxgi1_6-idxgifactory6-enumadapterbygpupreference)
- **Id:** `use-fast-gpu`

### Turn off background recording

Stops Xbox Game Bar from recording all the time so that you can save what just happened. Recording on purpose still works.

- **Expect:** Frees the video encoder and some memory, only if background recording was on.
- **Evidence:** Unmeasured. Microsoft documents the recording feature. Its cost was not measured here.
- **Risk:** Low · **Profiles:** Gaming, Aggressive
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-applicationmanagement)
- **Id:** `no-background-recording`

### Turn on Game Mode

Turns on Windows Game Mode. It is on by default, so this only changes PCs where it was switched off.

- **Expect:** While a game runs, Windows Update does not install drivers or ask to restart.
- **Evidence:** Documented. Microsoft describes what it does and says any FPS effect depends on the game and PC. Not measured here.
- **Risk:** Low · **Profiles:** Balanced, Gaming, Aggressive
- **Source:** [support.xbox.com](https://support.xbox.com/en-GB/help/games-apps/game-setup-and-play/use-game-mode-gaming-on-pc)
- **Id:** `game-mode`

## Privacy

### Turn off the advertising ID

Stops apps from using your advertising ID to follow what you do across apps. Same as the switch in Settings > Privacy.

- **Expect:** Privacy only. Does not change performance.
- **Evidence:** Documented. Writes the same per-user value as the Settings switch. Microsoft's guide documents that switch.
- **Risk:** Low · **Profiles:** Balanced, Gaming, Aggressive
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-advertising-id`

### Turn off tailored experiences

Stops Windows from using your diagnostic data to show personal tips, advertisements and recommendations.

- **Expect:** Privacy only. Does not change performance.
- **Evidence:** Documented. Writes the same value as the switch in Windows Settings. Microsoft documents the switch, not the value.
- **Risk:** Low · **Profiles:** none, choose it yourself
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/general-privacy-settings-in-windows-7c7f6a09-cebd-5589-c376-7f505e5bf65a)
- **Id:** `no-tailored-experiences`

### Turn off suggestions and tips

Stops suggested apps in Start, suggested content in Settings, tips, and apps that Windows installs without asking. Existing apps stay.

- **Expect:** Fewer advertisements. Does not change performance.
- **Evidence:** Documented. Writes the same values as several switches in Windows Settings. Microsoft documents the switches, not the values.
- **Risk:** Low · **Profiles:** none, choose it yourself
- **Source:** [support.microsoft.com](https://support.microsoft.com/en-us/windows/general-privacy-settings-in-windows-7c7f6a09-cebd-5589-c376-7f505e5bf65a)
- **Id:** `no-windows-suggestions`

### Stop tracking which apps you start

Windows no longer uses the apps you start to sort Start and search. The Run dialog also stops remembering what you typed.

- **Expect:** Privacy only. Does not change performance.
- **Evidence:** Documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** none, choose it yourself
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-app-launch-tracking`

### Hide your language list from websites

Websites can no longer read your list of languages from Windows. Some may open in another language.

- **Expect:** Privacy only. Does not change performance.
- **Evidence:** Documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** none, choose it yourself
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-language-list`

### Turn off online speech recognition

Your voice is not sent to Microsoft for recognition. Dictation with Windows + H stops working.

- **Expect:** Privacy only. Does not change performance.
- **Evidence:** Documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** none, choose it yourself
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-online-speech`

### Stop collecting typing and handwriting

Windows no longer builds a personal dictionary from what you type and write. Word suggestions get less personal.

- **Expect:** Privacy only. Does not change performance.
- **Evidence:** Documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** none, choose it yourself
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-typing-history`

### Stop feedback requests

Windows no longer asks for your opinion.

- **Expect:** Fewer interruptions. Does not change performance.
- **Evidence:** Documented. Microsoft's guide lists this exact value.
- **Risk:** Low · **Profiles:** none, choose it yourself
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `no-feedback-requests`

### Send only required diagnostic data

Limits diagnostic data to what Microsoft calls required. Windows Update keeps working. Settings then says that some options are managed.

- **Expect:** Privacy only. Does not change performance.
- **Evidence:** Documented. Microsoft documents level 1 as required data. Lower than that is only possible in Enterprise and Education editions.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights
- **Only for:** a Windows that is not an Insider version
- **Source:** [learn.microsoft.com (1)](https://learn.microsoft.com/en-us/windows/privacy/configure-windows-diagnostic-data-in-your-organization), [learn.microsoft.com (2)](https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services)
- **Id:** `required-diagnostics-only`

### Turn off activity history

Windows no longer stores or uploads which apps and files you used.

- **Expect:** Privacy only. Does not change performance.
- **Evidence:** Documented. Microsoft documents these three policies for Pro, Enterprise and Education. Home may ignore them.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy)
- **Id:** `no-activity-history`

### Keep web results out of Windows search

Searching from Start and the taskbar only looks on this PC.

- **Expect:** Privacy only. Does not change performance.
- **Evidence:** Documented. Microsoft documents this policy for Enterprise and Education only.
- **Risk:** Low · **Profiles:** none, choose it yourself · needs administrator rights
- **Only for:** Windows Enterprise or Education
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-search)
- **Id:** `no-web-search`

### Stop Store apps in the background

Store apps may no longer run while closed. Messages, mail, alarms and Phone Link then arrive late or not at all. Classic programs are not affected.

- **Expect:** Less background work, only if you have Store apps that do any.
- **Evidence:** Unmeasured. Microsoft documents the policy, and warns that Windows search may not work as expected. The gain was not measured here.
- **Risk:** Moderate · **Profiles:** none, choose it yourself · needs administrator rights
- **Source:** [learn.microsoft.com](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy)
- **Id:** `no-background-apps`

## Graphics

### Turn on hardware-accelerated GPU scheduling

The graphics card plans its own work instead of the CPU. NVIDIA needs it for DLSS Frame Generation. Same as the switch in Settings > System > Display > Graphics.

- **Expect:** Little or none by itself. Needed for some newer graphics features.
- **Evidence:** Unmeasured. Microsoft says most users should not notice a significant change. Microsoft documents the switch, not the value it writes. Not measured here.
- **Risk:** Moderate · **Profiles:** none, choose it yourself · needs administrator rights · works after a restart
- **Only for:** a graphics driver that supports it
- **Source:** [devblogs.microsoft.com](https://devblogs.microsoft.com/directx/hardware-accelerated-gpu-scheduling/)
- **Id:** `gpu-scheduling`
