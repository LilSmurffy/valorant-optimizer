# Security

## Report a problem

Please do not open a public issue. Use **Security > Report a vulnerability** on the GitHub page of this project. Only
the newest version gets fixes.

## What RemedyOS protects

- **Protected areas.** Every registry write goes through one check. It refuses Defender, the firewall, Windows Update,
  SmartScreen, Secure Boot, TPM, Memory Integrity and Core Isolation, processor security fixes and protection against
  attacks, driver signature checks, User Account Control, Safe Mode, the recovery environment, Windows servicing, keys that
  can stop or replace other programs, and the services and startup entries of Vanguard, Easy Anti-Cheat and BattlEye.
  Services, scheduled tasks, apps and Windows features have lists of their own: what Windows needs to start, sign in,
  connect, update or recover cannot be changed.
- **Few rights.** The app runs without administrator rights. The helper that gets them accepts tweak ids from its own
  built-in list, or a list of single changes, such as "this service, this start type". That list comes as a file whose
  SHA-256 is part of the approved command, so it cannot be swapped afterwards, and the helper checks every entry against
  the protected areas again. Recovery files and power plans are tied to your approval in the same way. It runs no scripts
  and no command text, and loads Windows' own libraries only from the System32 folder.
- **Cleanup.** You approve one exact list. RemedyOS scans again right before it starts, and does nothing if anything is different by then. Apps are uninstalled for your
  account only, through the interface of Windows, and never with a command that some program left behind. A preset file from somebody else can only choose among
  the built-in rules, and brings no approval with it.
- **Drivers** come from Windows Update, NVIDIA and Intel only, after you approved the list. A package has to carry the valid signature of its maker. The helper with administrator rights judges
  the list again, and checks SHA-256 and signature of a copy that only administrators can change. It accepts no address and no option, and leaves the signature check of Windows on. RemedyOS has
  no driver of its own.
- **Updates of RemedyOS** come from this project's releases on GitHub over an encrypted connection, and have to match the SHA-256 that GitHub names. If a new version does not start, the old one comes
  back. Nothing is installed before you say so.
- **Games.** Frame times come from events Windows writes anyway. RemedyOS does not open a game's process.
- **Saved originals.** Machine-wide originals are stored in `HKLM\SOFTWARE\RemedyOs`, where only administrators can
  write. Originals of your account are in `HKCU\Software\RemedyOs`, where any of your programs can write. That record can
  therefore only lead to changes in your account: if it names anything machine-wide, RemedyOS calls it damaged and uses
  none of it. A record that is damaged, incomplete or gone stops all changes until you decide.
- **Files from outside** are treated as untrusted: recovery files, snapshots, profiles, `.reg` files and old backups. Only
  settings that RemedyOS can change itself are taken, each is checked against the protected areas, and you see the list
  first. The commands in exported files contain only plain names, so an edited name cannot become a command.
- **Little network, and none in secret.** There is no telemetry. RemedyOS asks GitHub for a new version at the start and loads it, unless you switch that off. In the App Center, Windows Package
  Manager by Microsoft does the searching and downloading, after you asked for it. Windows Update, NVIDIA and Intel are asked for drivers when you press the button for it, or once a week if you
  switched that on. Delay tests and comparisons of DNS servers run when you start them. Its own downloads only go to fixed servers of GitHub, NVIDIA and Intel, never over an unencrypted
  connection. Links open in your browser. [Every case in one table](docs/GUIDE.md#what-goes-online).
- **Apps** are installed by id from a named source. RemedyOS never passes options to an installer, never skips the check of its hash, and never gives
  a package to its own helper with administrator rights. Lists of apps from outside can only tick something, not start it.
- **Installer files that you choose** are shown with the name in their signature. Without a valid one, you have to say that you trust the file. A file that changes after your yes is not started.
- **Releases** have SHA-256 checksums and a signed statement of where they were built. The installer only copies files and
  adds a Start menu entry. It runs no code of its own.

- **The helper is checked before it gets rights.** If other people on the PC can write to its folder, or .NET is told to load
  foreign code into it, it does not start. Its files are held until it is done. Details: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
- **Reports** for somebody who helps you stay on your PC until you hand them over. The names of the account and the PC are
  taken out. Read a report before you share it anyway.

## Known limits

- The portable version lies in a folder that your other programs can change. Someone who already runs code on your PC
  could replace the helper before you approve the administrator prompt. Use the installer if this matters to you: it puts
  RemedyOS in `Program Files`, where only administrators can write.
- The programs are not code-signed yet, so SmartScreen may warn about them, and Smart App Control does not let them start.
  [What each message means](docs/GUIDE.md#when-windows-blocks-remedyos). Never switch a protection off for RemedyOS.
- As long as RemedyOS is not signed, the SHA-256 of an update proves that the file is the one on GitHub, and not more. Whoever took over the project there could publish a bad version.
- NVIDIA's lookup service and Intel's list are official, but not made for other programs. If one changes, RemedyOS says that it does not understand the answer, and installs nothing from there.
- A driver can cause trouble although it is signed and official. RemedyOS can go back one step, and only if Windows kept the old driver.
  [What to do](docs/RECOVERY.md#after-a-new-driver)
- Installer files run with the rights that Windows gives them, like after a double-click. RemedyOS does not look into them for harmful parts. That is the work of your antivirus program.
- RemedyOS picked the apps in the App Center by their publisher, and looks every week whether the entries still fit. It does not test the programs
  themselves. Whether you trust a publisher is your decision.
- When User Account Control is off, every program has full rights, RemedyOS too. Home tells you.
