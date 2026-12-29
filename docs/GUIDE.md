# User guide

What each page of RemedyOS does, and what to do when something does not work. Undoing has a guide of its own:
[Undo and recover](RECOVERY.md). All tweaks with their risk and evidence are in [TWEAKS.md](TWEAKS.md), and all rules of the
cleanup in [CLEANUP.md](CLEANUP.md).

## Install, update, remove

There are two versions with the same files.

| | Installer (`-setup.msi`) | Portable (`-portable.zip`) |
| --- | --- | --- |
| Good for | Most people | Trying it, or a USB stick |
| Where it goes | `Program Files`, which only administrators can change | Any folder you choose |
| Start | From the Start menu | `RemedyOs.exe` in the folder |
| Update | In RemedyOS, under Settings. Or run the newer installer | In RemedyOS, under Settings. Or extract the newer ZIP into an empty folder |
| Remove | Windows Settings > Apps > Installed apps | Delete the folder |

The installer is the safer choice. The portable folder can be changed by every program you run, and one of its files
gets administrator rights when you approve a change.

**Which file?** `x64` for normal PCs. `arm64` is for Windows on ARM. It was only tried on virtual PCs, not on a physical one.

**Check the download first.** Compare it with its line in `SHA256SUMS.txt`, which is on the same release page. When the two are
different, the download is damaged or not ours: delete it.

```powershell
Get-FileHash .\RemedyOs-*
```

If Windows warns about the file or does not let it start, read [When Windows blocks RemedyOS](#when-windows-blocks-remedyos).

**Before you remove RemedyOS:** settings that you changed with it stay changed. To put them back, open **History & undo > Restore & backups** and
press Restore everything first. The saved originals stay on the PC either way, so you can install RemedyOS again later and
still go back. These are left behind:

- `HKLM\SOFTWARE\RemedyOs` and `HKCU\Software\RemedyOs`: the saved originals. Keep them as long as anything is changed
- `%LOCALAPPDATA%\LilSmurffy\RemedyOs`: preferences, benchmark results and the log. You can delete it
- `Documents\RemedyOs`: files you exported

### Updates

RemedyOS looks for a new version at each start, loads it, and says so. **Nothing is installed before you press Update** under **Settings > Updates**, where you also read what is new.

1. The file comes from the release page of this project on GitHub. RemedyOS compares its SHA-256 with the one that GitHub names, and deletes the file if they differ.
2. RemedyOS closes, a small helper exchanges the files, and RemedyOS opens again. The installed version needs administrator rights for that, the portable one does not.
3. If the new version cannot be installed or does not start, the one from before is put back, and RemedyOS tells you why.
4. **Go back** in the same place brings an earlier version, as long as GitHub still has it. Preferences, saved originals and history stay in both directions.

You only hear of previews if you use one. **Automatic updates** switches the look at the start off, and **Check now** still works. Versions up to 4.1.0-alpha.1 cannot do any of this
and need the new installer or ZIP once.

Administrators can install without questions with `msiexec /i RemedyOs-<version>-win-x64-setup.msi /qn`.

## First steps

1. Start RemedyOS normally, not as administrator. It changes nothing by itself.
2. Press **Scan my PC** on Home. It takes a few seconds and only reads.
3. Press **Review suggestions**. You see each change with what it is now, what may stop working, and the way back. Remove the tick from
   everything you want to keep.
4. Press the button at the bottom, for example **Apply 3 changes**. A last question names each of them again. Nothing happens before you
   agree there. Windows asks for administrator rights only if a change needs them.
5. RemedyOS looks at Windows again and shows a result for every change. To go back, press **Undo available changes**, or open **History & undo**
   whenever you like.

To look around without any risk, start it with `RemedyOs.exe --sandbox`. Changes then happen in memory only.

**Guided or advanced?** The switch **Advanced view** is on top of every page. The guided view says what something means. The advanced one adds
exact values, names of services and fine controls. Both show the same list, and switching changes nothing on your PC.

**Keyboard:** Ctrl+K finds pages, settings and actions, and is often the fastest way. The names of earlier versions work there too. Tab, arrow
keys, Space and Enter work everywhere, and Alt+Left goes back.

## The pages

The pictures show the sandbox mode on a virtual PC. It changes nothing in Windows.

The menu has six places: **Home**, **Optimize**, **Apps**, **Gaming**, **Drivers** and **History & undo**. Their pages are the tabs on top. **Advanced tools**
opens and closes, and holds what you rarely need. On a narrow window the menu shows symbols only. Coming from version 4.0? The page **Help** lists
[where every page went](MIGRATION.md#where-the-pages-are-now).

### Home

One large button with the next useful step: scan, review what was found, go on with a plan you began, or see what was interrupted. Below it are up to three
groups of suggestions, four ways to begin something, what to look at in PC health, and your last change with an Undo button.

![Home after a scan](images/home.png)

- **PC details:** what is in the PC, and live readings. "Not available" means that Windows does not provide the value. The processor temperature
  is always missing, because reading it needs a kernel driver, and RemedyOS installs none.
- **PC health:** protection, updates, drives, devices and crashes. The most important point comes first, and what is fine is folded away. When several
  devices report the same thing, they are one entry with their number. There is no score, because adding up unlike things would say nothing.
- **Recommendations:** advice that fits the hardware that was found, such as a screen that runs below its refresh rate. Each says why, and can be hidden.

### Optimize

#### Clean up Windows

Four steps: choose a goal, say what you use, review, results. Every rule behind it is in [CLEANUP.md](CLEANUP.md), and
[this is a saved list](examples/cleanup-plan.txt) of an invented laptop.

![Choosing a goal for the cleanup](images/cleanup-goal.png)

| Goal | For |
| --- | --- |
| Safe Essentials | Turns off suggestions and advertisements, and stops game launchers from opening by themselves. Uninstalls nothing |
| Balanced | The same, required diagnostic data only, and suggests optional apps |
| Competitive Gaming | Suggests promotional apps, stops chat programs and launchers at sign-in. Keeps games, anti-cheat, sound and the controls of your PC's maker |
| Laptop | Keeps cooling, battery limits, hotkeys, display switching, touchpad and power tools |
| Privacy | Turns off optional diagnostic data, personalization and usage reports of apps |
| Minimal / Advanced | The longest list. What has a larger effect is not ticked, so you decide one by one |
| Custom | Starts empty |

- **What do you use?** Everything that you keep ticked here is left alone together with the parts it needs, for example Game Pass, Bluetooth, printing
  or VPN. If you are not sure, keep it.
- **The labels:** *Selected* is in the plan. *Suggested* is only an idea until you tick it. *Already set* needs nothing. *Keep* is held back by
  something you use. *Needs review* has a larger effect. *Unavailable* does not exist here, is protected, or was not checked on your Windows.

![The review of a cleanup](images/cleanup-review.png)

- **The advanced view** shows the same list as a table, with the value now and the value then. "Show technical details" names the service, the task or the registry
  value. Your choices stay when you switch.

![The same review in the advanced view](images/cleanup-table.png)

- **Nothing happens before the last question.** It names every change once more, what stops working, and what can be put back.

![The last question before a cleanup](images/cleanup-approve.png)

- **Apps are never ticked for you.** They are uninstalled for your account only. Other accounts, and accounts that are made later, still have them. Data
  that an app stored on this PC can be gone for good, so that needs a tick of its own.
- **Save your choices** as a preset, export it, or open one from somebody else. A preset only fills the list. The list itself can be saved as a web page,
  text or JSON, without the names of your account and PC.
- **When something changed meanwhile,** RemedyOS notices, does nothing, and shows the list again. When it was cut off in the middle, Home says so at the next
  start, and [you decide how to go on](RECOVERY.md#a-cleanup-was-interrupted).
- **Which Windows?** The rules were written for six releases, from Windows 10 22H2 to Windows 11 26H2. On any other Windows, RemedyOS shows what it finds and
  selects nothing. [What was really tested on which](WINDOWS-COMPATIBILITY.md)

#### Everyday settings

Profiles of settings that make Windows faster, quieter or longer-lasting. This page uninstalls nothing.

| Profile | For |
| --- | --- |
| Balanced | Everyday use. Few changes |
| Gaming | Adds the power and graphics settings for games |
| Competitive | Gaming, plus an even mouse and fewer programs in the background |
| Performance | Gaming, plus settings that use more power and do not suit every PC. Called Aggressive up to version 3 |
| Battery Saver | Longer time on battery. The PC is slower while it is not plugged in |
| Privacy | Sends less to Microsoft and to advertisers |
| Minimal | Fewer things on the screen and in the background. For PCs with little memory, or for quiet |
| Custom | Your own choice |

![A profile of everyday settings](images/optimize.png)

Every tweak shows its risk, its disadvantages, and how well its benefit is supported. **A** means that the maker documents what it does,
**B** that a benefit was measured, and **C** that it depends on the PC or that nobody has shown a gain. Tweaks above low risk need
an extra tick. All tweaks are in **Tweak Explorer**, and your own profiles in **Profile Manager**, both under Advanced tools.

#### Telemetry & diagnostics

What Windows sends now, who decided that, and what you can turn down in Windows, Edge, Visual Studio Code and others. A review that starts here only holds
settings of this page. RemedyOS does not switch off update, security or licence services, and blocks no addresses. Windows is not silent
afterwards, and nothing that was sent before is erased. Programs with a switch of their own, such as Office, are listed with the way to it.

![What Windows sends, and who decided that](images/telemetry.png)

#### Privacy, Personalization, Windows AI

Settings that Microsoft documents. They make nothing faster. Some are policies, so Windows Settings may then say that
your organization manages an option. That is normal, and goes away when you restore the setting. If a real policy already decides about something,
or a company looks after the PC, RemedyOS says so and leaves it alone. The widgets of Windows 11 can only be switched off by you, in Windows
Settings > Personalization > Taskbar, because current versions refuse that change from every program.

#### Power

Every setting of every power plan, for charger and battery, with what is traded for what. Make a copy first and try things there. Each
setting can be put back alone. "Hidden settings" shows what Windows itself does not show; leave those alone unless you know them.

![Power plans with their settings](images/power.png)

### Apps

#### App Center

Finds, installs, updates and removes apps with **Windows Package Manager**, the package manager that Microsoft delivers with Windows as "App
Installer". RemedyOS only tells it which package you chose. It passes no options to it, and never skips the check of its hash. The installers run without
their windows, one after the other, together with what they need, and the page shows how far each one is.

![App Center with apps to choose from](images/app-center.png)

| Tab | What it is for |
| --- | --- |
| Browse | 289 apps in 19 categories that RemedyOS picked, each with its publisher and what it is for. Search, sort out by processor or source, and tick as many as you like. The list works without the internet. Below it you can search everything that Windows Package Manager knows |
| Installed | What is on this PC, also from elsewhere. "Not known" means that Windows Package Manager has no package for it. Update and remove such a program in Windows Settings |
| Updates | Newer versions, side by side with yours |
| Collections | Five small starter sets and your own. Save what is ticked as a collection, export it, or import one from another PC. An import only fills the list |
| Browsers & Extensions | Extensions that are widely used, with links to the stores of Firefox, Chrome and Edge. The store installs them, not RemedyOS |
| Official links | Programs that Windows Package Manager does not have, or not in a way that can be trusted. Opens the page of the maker |

**What happens when you install:**

1. RemedyOS asks the source for the current entry of each app and shows a review: name, version, publisher, source, licence terms,
   and whether an administrator prompt will come. What does not fit this PC or is already there is left out, with the reason.
2. After your yes, one app after the other is done. Windows allows only one installer at a time.
3. The administrator prompt comes from Windows for each installer that needs it. RemedyOS itself stays without those rights.
4. Afterwards RemedyOS looks whether Windows really lists the app. Each app has its own result. **Try again** repeats only what failed.

"Stop after this one" lets a running installer finish, because half an installation is worse than none. If RemedyOS is closed while something
runs, it asks first.

**Install files** is for installers that you already have. Choose one or several, and RemedyOS shows who signed each one before anything starts:

| Kind | How it runs |
| --- | --- |
| `.msi` | Windows Installer without a window. It asks for administrator rights only when the package is for everybody on this PC |
| `.msix`, `.appx` and their bundles | Windows installs them itself, only for you, and only with a valid signature |
| `.exe` made with Inno Setup, NSIS or WiX | With the options that the makers of these three describe for it |
| Any other `.exe` | Left out. RemedyOS does not guess options, because the wrong one could start something else. Start it yourself if you trust it |

They use their standard choices, and never restart the PC. If a file changes between your yes and its turn, it is not started. RemedyOS did not choose these files and cannot say whether
they are safe.

**The Microsoft Store** is off until you agree to its terms, because it learns the region of your PC. **Compare versions online** happens when
you press Check now, or each time you open the page if you choose that.

**"Windows Package Manager is not on this PC":** the button opens App Installer in the Microsoft Store. Everything else in RemedyOS works without
it. On a new Windows account, the first app that another program installs only for you can take two minutes to show up here.

#### Installed apps

Five lists: apps that are suggested for removal, apps you installed yourself, extras of Windows, tools that your hardware needs, and desktop programs. Select an
app to see its publisher and what needs it. Parts that Windows, security or other apps need cannot be selected. Most Store apps can be installed again from
**Restore & backups**. Remove desktop programs in Windows Settings.

### Gaming

![A game with a gaming profile](images/games.png)

RemedyOS never changes a game's files, memory or anti-cheat, and never touches its graphics quality.

- **Games:** the games of ten launchers. **Play** opens the launcher of the game, as its own shortcut does. A game is missing, or RemedyOS
  does not know its program file? Press **Add a game** and choose its program.
- **Set up gaming profile:** what may change while this game runs, such as the power plan or slower background programs. **Play with profile** then shows
  what it would switch on, asks, and puts your own settings back when the game exits. If the PC was switched off meanwhile, the page offers to do that.
- **Measure frames,** in the menu of a running game: average, slowest frames and hitches, from Windows' own events. Needs administrator rights.
- **Benchmarks:** compares this PC with itself before and after a change, runs single tests, and holds the recordings, analysis and statistics of your games,
  with the real VALORANT FPS from the game's own log files. Compare the same game mode only, and RemedyOS says when the conditions were not the same.

To compare before and after:

1. Close games and other programs, and use the same power source.
2. Press **Take a snapshot**, with three rounds or more.
3. Change one thing. Restart if it needs that. Take another snapshot.

RemedyOS only says "better" or "worse" when a change is clearly larger than chance. These are synthetic tests. Only a real game shows what
a real game does. How it works: [BENCHMARKS.md](BENCHMARKS.md). The snapshots in the picture are invented.

![Two invented snapshots compared](images/benchmark.png)

### Drivers

#### Drivers

Newer drivers for graphics, Wi-Fi, Bluetooth, sound, network and chipset, loaded and installed here.

![Drivers](images/drivers.png)

1. **Check for driver updates** asks Windows Update, and NVIDIA or Intel when you have a device of theirs.
2. **Update drivers** shows the list: the version now and the new one, where it comes from, how large it is, and whether Windows has to restart. Untick what you do not want. You can also
   review a single driver at its device.
3. RemedyOS makes a restore point if you leave that ticked. If Windows cannot make one, nothing is installed.
4. Then it loads, checks and installs one after the other. The page shows how far it is. You can stop while something is loading, but not in the middle of an installation.
5. Afterwards RemedyOS asks the device itself which driver it uses and whether it works. When Windows has to restart first, it looks again after that.

| Device | Where the driver comes from | What you can choose |
| --- | --- | --- |
| NVIDIA GeForce | NVIDIA: the newest Game Ready driver for exactly this card. Also Windows Update | **Driver only**, **Minimal** (with sound through HDMI and PhysX, each can be left out) or **Everything** (also the NVIDIA App) |
| Intel graphics in the processor | Intel, or Windows Update | **Driver only** and **Minimal** leave out Intel's app |
| Intel Wi-Fi cards | Intel, or Windows Update | |
| AMD, Intel Arc cards and Qualcomm graphics | Windows Update | |
| Bluetooth, sound, network, chipset and others | Windows Update | |

- **For a laptop, the driver of its maker comes first.** It knows the hotkeys, the display switching and the cooling of that model. RemedyOS prefers what Windows Update offers for exactly
  your model, and links the support page of the maker as a second opinion.
- **Why AMD only through Windows Update?** AMD describes no way to install its package without its window and with a choice of parts, and its website turns programs away. Windows Update has
  AMD's drivers too, often some weeks later.
- **RemedyOS never calls a driver up to date,** because no single source knows everything. If everything works, you can leave it.
- No cleanup, profile or preset ever contains a driver. RemedyOS installs none while a game runs, on battery, or when a restart is pending.
- **Something is wrong afterwards?** Press **Go back to the old driver**. [More ways back](RECOVERY.md#after-a-new-driver).
- **Components** lists the optional parts of a driver package, such as an overlay or HDMI sound, and what is lost without them. **Optimize** has five
  goals, for example low delay or a quiet laptop. Neither touches the driver.

This could not be tried on real devices yet: [what was tested](TEST-RESULTS.md#not-tested).

#### Displays & tuning

Every screen with its resolution, refresh rate, scale, HDR and connection, the graphics settings of Windows, shader caches, and a guide to undervolting. A
screen that runs below its refresh rate is the most common thing to find here. RemedyOS never changes clocks, voltages, fans or temperature limits.

### History & undo

Everything that takes you back. **Recent changes** lists every action with all its parts, and what something else changed since. **Restore & backups**
holds the saved originals, snapshots, recovery files, restore points, and removed apps that can be installed again. How to use each of them is in
[Undo and recover](RECOVERY.md).

![Restore and backups](images/recovery.png)

### Advanced tools

| Page | What it is for |
| --- | --- |
| Services, Startup apps, Scheduled tasks, Windows features | Switch things off one by one. Select something to see its publisher, its file, how risky it is, and what needs it. What Windows, security or anti-cheat need is protected. In Startup apps, **Worth a look** shows what used much memory or processor time |
| Tweak Explorer | All [73 tweaks](TWEAKS.md) with benefit, disadvantages, risk, evidence and source |
| Profile Manager | Your own profiles of everyday settings: compare, export, import |
| CPU & memory | What the processor and the power plan are really set to, which programs use the most, and the page file |
| Devices | Processor cores and their kinds, cards, USB and Bluetooth. **Measure for 3 seconds** shows how much time interrupts take on each thread. Much of it can make sound crackle and games stutter. RemedyOS moves no interrupts and writes no MSI values, because wrong ones can stop Windows from starting |
| Sound | Volume and mute change right away, like in the taskbar. Also which devices Windows uses, and their formats |
| Storage | Drive health, large files, and cleaning up. Nothing is ticked for you. **Deleted files do not come back,** and this is the one page where undoing is impossible |
| Network | Delay, jitter and lost packets, DNS for each adapter, and a comparison of DNS servers. Test your router first: if that is bad already, the problem is in your home. No setting here promises a lower ping |
| Firmware & security | BIOS version with a link to its maker, Secure Boot, TPM, Memory Integrity, Smart App Control. It only reads, and explains what each of them does for you |
| Bad Tweak Detector | Looks for settings that do harm or nothing: leftovers of tweaking tools, advice from old forums, broken services. It only looks. Switch on **Allow corrections** to get a button where a correction is certain and can be undone |
| System diagnostics | What Windows wrote down when something went wrong. **Save a report** writes one text file for somebody who helps you, without the names of your account and PC. It is sent nowhere. Read it before you give it away |
| Windows tools | The four steps that Microsoft describes to check and repair Windows, with the real progress. Go from top to bottom, and stop when a check finds nothing. They do not make a healthy PC faster. Below that, 30 tools of Windows can be searched and opened |
| Registry tools | Only in the advanced view. Security, update and anti-cheat areas are read only |

![A changed service, next to a protected one](images/services.png)

### Settings, Help

Theme, accent color, less movement, sounds, refresh time, start page, advanced view, log and [updates](#updates).

- **Less movement** turns off every animation. RemedyOS also stands still when the animation effects of Windows are off.
- **Sounds** play when you press a button, choose something, or when work is done. They are part of the system sounds, so "System sounds" in the volume mixer of Windows makes them quieter.
- Automatic updates are on. The checks for suggestions at the start and for drivers once a week are off until you switch them on, and only tell you.

Nothing of this runs while RemedyOS is closed.

## What goes online

RemedyOS works without the internet. These are all the times it uses it:

| When | Who is asked | What they learn |
| --- | --- | --- |
| You search, compare, install or update in the App Center | Windows Package Manager asks Microsoft's source, and downloads from the address the maker of the app gave | Your address, like for every download, and what you look for or install. RemedyOS names itself as the program that asks |
| You switched on the Microsoft Store there | The Microsoft Store | The region of the PC too |
| RemedyOS starts, unless you switched automatic updates off, or you press Check now | GitHub, for the list of versions and the file of a new one | Your address, like for every download |
| You test the connection or compare DNS servers | The address and the DNS servers you see on the page | Your address and the test name that was looked up |
| You press Check for driver updates, or switched on the weekly check | Windows Update, which is a part of Windows | The hardware IDs of your devices, as in every search for updates. RemedyOS adds nothing |
| The same, and you have a GeForce card | NVIDIA | Your address, which GeForce card you have, and whether it is Windows 10 or 11 |
| The same, and you have graphics or Wi-Fi of Intel | Intel, for its public list of drivers | Your address. RemedyOS looks for your devices in that list itself |
| You approve drivers | Windows Update, NVIDIA or Intel, for exactly these. Windows also asks the company behind a signature whether it is still valid | The same as for every download |
| You repair the store of system files | Windows asks Windows Update for good copies | The same as for updates |
| You click a link | Your browser opens it | |

There is no account and no tracking. The [privacy part of the security page](../SECURITY.md#what-remedyos-protects) says more.

## Command line

`remedyos-cli.exe` is in the same folder and can do nearly everything the app can. Open a terminal in that folder, for the
installer version with `cd "$env:ProgramFiles\RemedyOs"`.

| Command | What it does |
| --- | --- |
| `status` | What Windows is set to, and advice. Changes nothing |
| `cleanup --preset Balanced` | Shows what a cleanup would change. `--without Teams,Vpn` says what you do not use, `--include` and `--keep` decide about single rules, `--export list.html` saves the list |
| `cleanup --preset Balanced --apply` | Makes the changes, after asking. For scripts, `--approve <code>` agrees to exactly the list with this code. It fails when anything changed meanwhile |
| `drivers --check` | The devices, their drivers, and what Windows Update, NVIDIA and Intel offer. Installs nothing |
| `plan --profile Gaming` | Shows what a profile would change |
| `apply --profile Gaming` | Changes it, after asking |
| `restore --all` | Puts every original back |
| `restore --app <name>` | Installs an app again that RemedyOS removed |
| `check` | Checks that every original can go back |
| `health`, `advice`, `problems` | Health, recommendations, and what Windows recorded about crashes |
| `scan` | The Bad Tweak Detector. Only looks |
| `power --compare Balanced` | What your power plan does differently |
| `lab take --name Before` | Takes a snapshot of measurements. `lab compare` compares the last two |
| `apps list browser`, `apps search vlc` | Looks for apps in the list of RemedyOS, or in everything Windows Package Manager knows |
| `apps install Mozilla.Firefox` | Shows what it is, asks, then installs it. Also `update` (with `--all`) and `remove` |
| `apps export --file my-apps.json` | Writes a list for another PC. `apps preview --file` shows what a list holds, `apps install --file` installs it |
| `windows --step CheckImage` | Lets Windows check its files. Also `ScanImage`, `RepairImage` and `RepairFiles` |
| `report` | Writes a report for somebody who helps you |
| `list Services` | Lists services. Also `Apps`, `Startup`, `Tasks`, `Drives` and more |
| `bench --test Cpu` | Runs a benchmark |
| `--help` | All commands. `apply --help` shows the options of one |

Add `--sandbox` to try a command in memory, and `--json` for output that scripts can read.

## When something does not work

| Problem | What to do |
| --- | --- |
| A game or program behaves strangely after a change | Undo the last change under **History & undo** |
| A tweak says "Changed since" | Windows, a driver or another tool set the value again. Apply it again, or restore it |
| A setting jumps back after each start | Tools of laptop makers often set their own power plan. Decide which of the two is in charge |
| "Saved originals are damaged" | RemedyOS changes nothing until you repair the record: [how](RECOVERY.md#saved-originals-are-damaged) |
| Windows does not start | [What to do without Windows](RECOVERY.md) |
| RemedyOS does not start, or Windows warns about it | [When Windows blocks RemedyOS](#when-windows-blocks-remedyos). It needs Windows 10 version 2004 or newer |
| Windows never asks for administrator rights | User Account Control is off. RemedyOS works, but every program then has full rights. Better switch it on |
| An app was installed, but the App Center says "Not confirmed" | Its installer may still be open or at work. Look for its window, or choose Check now a little later |
| Valorant or its anti-cheat complains | RemedyOS does not touch Vanguard. Restore everything, restart, and check again |

### When Windows blocks RemedyOS

Windows trusts programs that carry the signature of a known publisher, or that many people have downloaded. As long as a version says
"not signed" on its release page, it has neither. Several protections react to that, each in its own way. **Please leave all of them
on, and do not add an exclusion for RemedyOS.** No tweak is worth that.

| What you see | Who says it | What to do |
| --- | --- | --- |
| "This file isn't commonly downloaded" | The browser | Compare the checksum. If it is right, you can keep the file |
| "Windows protected your PC" | SmartScreen | Compare the checksum. SmartScreen does not say that the file is harmful, only that it does not know it. **More info** shows who made it, and the decision is yours |
| "Smart App Control blocked a part of this app", "An Application Control policy has blocked this file", or Setup stops with "Smart App Control is on" | Smart App Control | An unsigned version cannot run on this PC, and there is no way to allow a single program. Wait for a signed version. Switching Smart App Control off only for RemedyOS is a bad trade |
| "Your organization used Device Guard" or "This app has been blocked by your system administrator" | A rule of your company or school | Ask whoever looks after the PC |
| Windows Security names a **threat**, or a file disappears right after the download or while the ZIP is being unpacked | Microsoft Defender or another antivirus program | Do not open the file. See below |
| "RemedyOS could not start. Files are missing from its folder" | RemedyOS itself | The ZIP was not unpacked completely, or something removed a file. Unpack all of it into a new folder, or use the installer |

**If antivirus software names a threat:** delete the file. Then open an issue with the version, the name of the threat and the checksum,
without the file. If the checksum matches the release page, Microsoft can check the file again: you can send it in at
[microsoft.com/wdsi/filesubmission](https://www.microsoft.com/wdsi/filesubmission).

**What exactly was blocked?** These two only read, and change nothing. The first says whether Smart App Control is on, the second lists
the files it blocked last:

```powershell
(Get-MpComputerStatus).SmartAppControlState
```

```powershell
Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-CodeIntegrity/Operational'; Id = 3033, 3077 } -MaxEvents 10 | Format-List TimeCreated, Message
```

**It starts and closes again, or shows no window?** Each start writes `%LOCALAPPDATA%\LilSmurffy\RemedyOs\Logs\startup.log`, one line
for each step. The names of your account and your PC are taken out. When the file is not there at all, Windows stopped the program
before its first line, and the table above applies.

The origin that GitHub signs (`gh attestation verify`) proves that a file was built from this source code. It is no signature of a
publisher, and Windows does not look at it.

Still stuck? Open an issue on [GitHub](https://github.com/LilSmurffy/valorant-optimizer/issues) with your Windows version, the
RemedyOS version, and the file that `remedyos-cli.exe report` writes. Read it first. Look through the logs before you attach them: they can contain names
of programs and folders. Report security problems as [SECURITY.md](../SECURITY.md) says, not in an issue.
