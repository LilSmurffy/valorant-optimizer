# User guide

What each page of RemedyOs does, and what to do when something does not work. Undoing has a guide of its own:
[Undo and recover](RECOVERY.md). All tweaks with their risk and evidence are in [TWEAKS.md](TWEAKS.md).

## Install, update, remove

There are two versions with the same files.

| | Installer (`-setup.msi`) | Portable (`-portable.zip`) |
| --- | --- | --- |
| Good for | Most people | Trying it, or a USB stick |
| Where it goes | `Program Files`, which only administrators can change | Any folder you choose |
| Start | From the Start menu | `RemedyOs.exe` in the folder |
| Update | Run the newer installer. It replaces the old version | Close RemedyOs and extract the newer ZIP into an empty folder |
| Remove | Windows Settings > Apps > Installed apps | Delete the folder |

The installer is the safer choice. The portable folder can be changed by every program you run, and one of its files
gets administrator rights when you approve a change.

**Which file?** `x64` for normal PCs. `arm64` is for Windows on ARM. It was only tried on a virtual PC, not on a real one.

**The warning from Windows.** The programs are not signed yet, so Windows SmartScreen may say "Windows protected your PC".
Do not click it away unseen. First compare the checksum of your download with its line in `SHA256SUMS.txt`:

```powershell
Get-FileHash .\RemedyOs-*
```

**Before you remove RemedyOs:** settings that you changed with it stay changed. To put them back, open **Backup & Recovery** and
press Restore everything first. The saved originals stay on the PC either way, so you can install RemedyOs again later and
still go back. These are left behind:

- `HKLM\SOFTWARE\RemedyOs` and `HKCU\Software\RemedyOs`: the saved originals. Keep them as long as anything is changed
- `%LOCALAPPDATA%\LilSmurffy\RemedyOs`: preferences, benchmark results and the log. You can delete it
- `Documents\RemedyOs`: files you exported

Administrators can install without questions with `msiexec /i RemedyOs-<version>-win-x64-setup.msi /qn`.

## First steps

1. Start RemedyOs normally, not as administrator. It changes nothing by itself.
2. Look at **System Health** and **Recommendations**. They list things that often bring more than any tweak, such as a
   screen that runs below its refresh rate.
3. Open **Smart Optimize** and choose a profile. Only tweaks that fit your PC are selected. The Review button shows each value now
   and afterwards. Nothing changes before you confirm there.
4. Windows asks for administrator rights only if a change needs them.
5. RemedyOs reads every value back and tells you what worked. To undo, press Restore next to a tweak.

To look around without any risk, start it with `RemedyOs.exe --sandbox`. Changes then happen in memory only.

**Keyboard:** Ctrl+K finds pages, tweaks and actions, and is often the fastest way. Tab, arrow keys and Enter work everywhere.

## The pages

The pictures show the sandbox mode, which changes nothing in Windows.

### Overview

- **Dashboard:** live readings, and one line each for health, tweaks and backup. "Not available" means that Windows does not provide
  the value. The processor temperature is always missing, because reading it needs a kernel driver, and RemedyOs installs none.
- **System Health:** protection, updates, drives, devices and crashes, one fact at a time. There is no score, because adding up unlike
  things would say nothing.
- **Recommendations:** what suits the hardware that was found, and why. Hide what you do not want to see again.

### Smart Optimize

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

Every tweak shows its risk, its disadvantages, and how well its benefit is supported. **A** means that the maker documents what it does,
**B** that a benefit was measured, and **C** that it depends on the PC or that nobody has shown a gain. Tweaks above low risk need
an extra tick. All tweaks are in **Tweak Explorer**, and your own profiles in **Profile Manager**.

![A tweak with everything that is known about it](images/tweaks.png)

### Gaming Center

- **Start session:** switches on what you chose for this game, waits for it, and puts your own settings back when it
  ends. It can also use another power plan and slow down background programs that you pick. If the PC was switched off meanwhile, the page
  offers to put things back.
- **Use fast graphics:** the same choice as in Windows Settings > System > Display > Graphics.
- **Measure frames** in the menu: average, slowest frames and hitches of a running game, from Windows' own events. Needs
  administrator rights. It does not touch the game. All measurements stay in a list, so you can compare them.
- **Your real VALORANT FPS:** from the game's own log files. Compare the same game mode only. You see it when VALORANT is on this PC.
- A game is missing, or RemedyOs "does not know which program file is the game"? Press Add a game and choose its program.

### CPU & Memory, GPU & Graphics

What the hardware and the power plan are really set to, which programs use the most, the page file, shader caches, and
a guide to undervolting. RemedyOs never changes clocks, voltages, fans or temperature limits.

### Power Management

Every setting of every power plan, for charger and battery, with what is traded for what. Make a copy first and try things there. Each
setting can be put back alone. "Hidden settings" shows what Windows itself does not show; leave those alone unless you know them.

### Network

Delay, jitter and lost packets to an address of your choice, DNS for each adapter, and a comparison of DNS servers. Test your router
first: if that is bad already, the problem is in your home. No setting here promises a lower ping.

### Storage

Drive health, large files, and cleaning up. Nothing is ticked for you. **Deleted files do not come back,** this is
the one page where undoing is impossible. Windows' own temporary files are left to Windows Settings.

### Apps & Debloat, Services, Startup Manager, Scheduled Tasks, Windows Features

Remove apps, and switch off what starts by itself. Select something to see its publisher, its file, how risky it is, and what needs it.
Parts that Windows, security or anti-cheat need are protected. You can get most Store apps back with Install again on the page Backup &
Recovery. Remove classic programs in Windows Settings.

![A changed service, next to a protected one](images/services.png)

### Privacy, Windows AI, Personalization

Settings that Microsoft documents. They make nothing faster. Some are policies, so Windows Settings may then say that
your organization manages an option. That is normal, and goes away when you restore the setting.

### Bad Tweak Detector

Looks for settings that do harm or nothing at all: leftovers of tweaking tools, advice from old forums, broken services, startup entries
that lead nowhere. It only looks. Switch on **Allow corrections** to get a button where a correction is certain and can be undone. "Worth a look"
means unusual, not wrong.

### Benchmark Lab

Compares this PC with itself, before and after a change:

1. Close games and other programs, and use the same power source.
2. Press **Take a snapshot**, with three rounds or more.
3. Change one thing. Restart if it needs that. Take another snapshot.

RemedyOs only says "better" or "worse" when a change is clearly larger than chance. These are synthetic tests. Only a real game shows what
a real game does. How it works: [BENCHMARKS.md](BENCHMARKS.md). The snapshots in the picture are invented.

![Two snapshots compared](images/benchmark.png)

### System Diagnostics

What Windows itself wrote down when something went wrong: blue screens, crashes, drive errors, slow starts. **Save a report** writes one text file
for somebody who helps you, without the names of your account and PC. It is sent nowhere. Read it before you give it away.

### Backup & Recovery, Change History

Everything that takes you back: saved originals, snapshots, recovery files and restore points. How to use each of them is in
[Undo and recover](RECOVERY.md). Change History shows every click with all its parts, and what something else changed since.

![Backup and recovery](images/recovery.png)

### Registry Tools

Hidden until you switch on advanced mode in Settings. Security, update and anti-cheat areas are read only.

### Settings

Theme, accent color, less movement, refresh time, start page, advanced mode, log and the update check. The check is off until you switch
it on. It asks GitHub for the newest version number, and downloads nothing.

## Command line

`remedyos-cli.exe` is in the same folder and can do nearly everything the app can. Open a terminal in that folder, for the
installer version with `cd "$env:ProgramFiles\RemedyOs"`.

| Command | What it does |
| --- | --- |
| `status` | What Windows is set to, and advice. Changes nothing |
| `plan --profile Gaming` | Shows what a profile would change |
| `apply --profile Gaming` | Changes it, after asking |
| `restore --all` | Puts every original back |
| `check` | Checks that every original can go back |
| `health`, `advice`, `problems` | Health, recommendations, and what Windows recorded about crashes |
| `scan` | The Bad Tweak Detector. Only looks |
| `power --compare Balanced` | What your power plan does differently |
| `lab take --name Before` | Takes a snapshot of measurements. `lab compare` compares the last two |
| `report` | Writes a report for somebody who helps you |
| `list Services` | Lists services. Also `Apps`, `Startup`, `Tasks`, `Drives` and more |
| `bench --test Cpu` | Runs a benchmark |
| `--help` | All commands. `apply --help` shows the options of one |

Add `--sandbox` to try a command in memory, and `--json` for output that scripts can read.

## When something does not work

| Problem | What to do |
| --- | --- |
| A game or program behaves strangely after a change | Restore the last change. Change History shows what it was |
| A tweak says "Changed since" | Windows, a driver or another tool set the value again. Apply it again, or restore it |
| A setting jumps back after each start | Tools of laptop makers often set their own power plan. Decide which of the two is in charge |
| "Saved originals are damaged" | RemedyOs changes nothing until you repair the record: [how](RECOVERY.md#saved-originals-are-damaged) |
| Windows does not start | [What to do without Windows](RECOVERY.md) |
| RemedyOs does not start | It needs Windows 10 version 2004 or newer. Extract the whole ZIP, do not start the program inside it |
| Windows never asks for administrator rights | User Account Control is off. RemedyOs works, but every program then has full rights. Better switch it on |
| Valorant or its anti-cheat complains | RemedyOs does not touch Vanguard. Restore everything, restart, and check again |

Still stuck? Open an issue on [GitHub](https://github.com/LilSmurffy/valorant-optimizer/issues) with your Windows version, the
RemedyOs version, and the file that `remedyos-cli.exe report` writes. Read it first. Look through the log before you attach it: it can contain names
of your folders and programs. Report security problems as [SECURITY.md](../SECURITY.md) says, not in an issue.
