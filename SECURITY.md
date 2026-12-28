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
- **Graphics drivers.** Only Windows Update installs them, one at a time, after you approved exactly this one. The helper with administrator rights searches and judges
  again by itself. It accepts no file, no address and no option, and leaves the signature check of Windows on. RemedyOS has no driver of its own.
- **Games.** Frame times come from events Windows writes anyway. RemedyOS does not open a game's process.
- **Saved originals.** Machine-wide originals are stored in `HKLM\SOFTWARE\RemedyOs`, where only administrators can
  write. Originals of your account are in `HKCU\Software\RemedyOs`, where any of your programs can write. That record can
  therefore only lead to changes in your account: if it names anything machine-wide, RemedyOS calls it damaged and uses
  none of it. A record that is damaged, incomplete or gone stops all changes until you decide.
- **Files from outside** are treated as untrusted: recovery files, snapshots, profiles, `.reg` files and old backups. Only
  settings that RemedyOS can change itself are taken, each is checked against the protected areas, and you see the list
  first. The commands in exported files contain only plain names, so an edited name cannot become a command.
- **Little network, and none in secret.** There is no telemetry. RemedyOS connects for a delay test or a
  comparison of DNS servers that you start, and for the update check, which asks GitHub for the newest version number. The check at the start is off unless
  you switch it on. In the App Center, Windows Package Manager by Microsoft does the searching and downloading, after you asked for it. Windows Update is asked for a graphics driver when you
  press the button for it, or once a week if you switched that on. RemedyOS has no download code of its own. Links open in your browser. [Every case in one table](docs/GUIDE.md#what-goes-online).
- **Apps** are installed by id from a named source. RemedyOS never passes options to an installer, never skips the check of its hash, and never gives
  a package to its own helper with administrator rights. Lists of apps from outside can only tick something, not start it.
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
- A driver can cause trouble although it is signed and offered by Windows Update. RemedyOS cannot bring the old one back by itself.
  [What to do](docs/RECOVERY.md#after-a-new-graphics-driver)
- RemedyOS picked the apps in the App Center by their publisher, and looks every week whether the entries still fit. It does not test the programs
  themselves. Whether you trust a publisher is your decision.
- When User Account Control is off, every program has full rights, RemedyOS too. Home tells you.
