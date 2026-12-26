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

**Before you remove RemedyOs:** settings that you changed with it stay changed. To put them back, open **Recovery** and
press Restore everything first. The saved originals stay on the PC either way, so you can install RemedyOs again later and
still go back. These are left behind:

- `HKLM\SOFTWARE\RemedyOs` and `HKCU\Software\RemedyOs`: the saved originals. Keep them as long as anything is changed
- `%LOCALAPPDATA%\LilSmurffy\RemedyOs`: preferences, benchmark results and the log. You can delete it
- `Documents\RemedyOs`: files you exported

Administrators can install without questions with `msiexec /i RemedyOs-<version>-win-x64-setup.msi /qn`.

## First steps

1. Start RemedyOs normally, not as administrator. It changes nothing by itself.
2. Look at the **Dashboard**. "Worth doing yourself" lists things that often bring more than any tweak, such as a
   screen that runs below its refresh rate.
3. Open **Optimize** and choose a profile. Only tweaks that fit your PC are selected. The Review button shows each value now
   and afterwards. Nothing changes before you confirm there.
4. Windows asks for administrator rights only if a change needs them.
5. RemedyOs reads every value back and tells you what worked. To undo, press Restore next to a tweak.

To look around without any risk, start it with `RemedyOs.exe --sandbox`. Changes then happen in memory only.

## The pages

The pictures show the sandbox mode, which changes nothing in Windows.

### Dashboard

Live readings, the parts of your PC, and advice. "Not available" means that Windows does not provide the value. The
processor temperature is always missing, because reading it needs a kernel driver, and RemedyOs installs none.

### Optimize

| Profile | For |
| --- | --- |
| Balanced | Everyday use. Few changes |
| Gaming | Adds the power and graphics settings for games |
| Aggressive | Also what is only optional for your PC |
| Custom | Your own choice |

Every tweak shows its risk, how good the evidence is, and a link to the maker's documentation. **Measured** means with
numbers from a real PC, **Documented** means that the maker describes the effect, and **Unmeasured** means that nobody has
shown a gain. Tweaks above low risk need an extra tick.

### Games

- **Start session:** switches on the settings you chose, waits for the game, and puts your own settings back when the game
  ends. If the PC was switched off meanwhile, the page offers to put them back.
- **Use fast graphics:** the same choice as in Windows Settings > System > Display > Graphics.
- **Measure frames** in the menu: average and slowest frames of a running game, from Windows' own events. Needs
  administrator rights. It does not touch the game.
- **Your real VALORANT FPS:** from the game's own log files. Compare the same game mode only.
- A game is missing, or RemedyOs "does not know which program file is the game"? Press Add a game and choose its program.

### Processor and memory, Graphics

What the hardware and the power plan are really set to, which programs use the most, the page file, shader caches, and
a guide to undervolting. RemedyOs never changes clocks, voltages, fans or temperature limits.

### Storage

Drive health, what fills a folder, and cleaning up. Nothing is ticked for you. **Deleted files do not come back,** this is
the one page where undoing is impossible. Windows' own temporary files are left to Windows Settings.

### Network

Delay, jitter and lost packets to an address of your choice, and DNS for each adapter. Test your router first: if that is
bad already, the problem is in your home. No setting here promises a lower ping.

### Apps, Startup and services

Remove apps, and switch off what starts by itself. Parts that Windows, security or anti-cheat need are protected. You can
get most Store apps back with Install again on the Recovery page. Remove classic programs in Windows Settings.

### Privacy

12 settings that Microsoft documents. They make nothing faster. Some are policies, so Windows Settings may then say that
your organization manages an option. That is normal, and goes away when you restore the setting.

### Registry

Hidden until you switch on advanced mode in Settings. Security, update and anti-cheat areas are read only.

### Benchmark

Compares this PC with itself, before and after a change. For a result you can trust:

1. Close games and other programs, and use the same power source.
2. Run the test twice before you change anything. The difference is what chance alone does.
3. Change one thing, and run it twice again.

RemedyOs says "No real difference" when a change is not clearly larger than the one between runs. These are synthetic
tests. Only a real game shows what a real game does.

![The Benchmark page](images/benchmark.png)

### Recovery

Everything that takes you back: saved originals, snapshots, recovery files and restore points. How to use each of them is in
[Undo and recover](RECOVERY.md).

![The Recovery page](images/recovery.png)

### Settings

Theme, refresh time, start page, advanced mode, log, profile files and the update check. The check is off until you switch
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
| `list Services` | Lists services. Also `Apps`, `Startup`, `Tasks`, `Drives` and more |
| `bench --test Cpu` | Runs a benchmark |
| `--help` | All commands. `apply --help` shows the options of one |

Add `--sandbox` to try a command in memory, and `--json` for output that scripts can read.

## When something does not work

| Problem | What to do |
| --- | --- |
| A game or program behaves strangely after a change | Restore the last change. On the Recovery page, the history shows what it was |
| A tweak says "Changed since" | Windows, a driver or another tool set the value again. Apply it again, or restore it |
| A setting jumps back after each start | Tools of laptop makers often set their own power plan. Decide which of the two is in charge |
| "Saved originals are damaged" | RemedyOs changes nothing until you repair the record: [how](RECOVERY.md#saved-originals-are-damaged) |
| Windows does not start | [What to do without Windows](RECOVERY.md) |
| RemedyOs does not start | It needs Windows 10 version 2004 or newer. Extract the whole ZIP, do not start the program inside it |
| Windows never asks for administrator rights | User Account Control is off. RemedyOs works, but every program then has full rights. Better switch it on |
| Valorant or its anti-cheat complains | RemedyOs does not touch Vanguard. Restore everything, restart, and check again |

Still stuck? Open an issue on [GitHub](https://github.com/LilSmurffy/valorant-optimizer/issues) with your Windows version, the
RemedyOs version, and what `remedyos-cli.exe check` says. Look through the log before you attach it: it can contain names
of your folders and programs. Report security problems as [SECURITY.md](../SECURITY.md) says, not in an issue.
