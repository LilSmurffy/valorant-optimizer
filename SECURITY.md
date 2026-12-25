# Security

## Report a problem

Please do not open a public issue. Use **Security > Report a vulnerability** on the GitHub page of this project. Only
the newest version gets fixes.

## What RemedyOs protects

- **Protected areas.** Every registry write goes through one check. It refuses Defender, the firewall, Windows Update,
  Secure Boot, TPM, Memory Integrity and Core Isolation, driver signature checks, User Account Control, the recovery
  environment, Windows servicing, and the services and startup entries of Vanguard, Easy Anti-Cheat and BattlEye. Services, scheduled tasks,
  apps and Windows features have lists of their own: what Windows needs to start, sign in, connect, update or recover
  cannot be changed.
- **Few rights.** The app runs without administrator rights. The helper that gets them accepts tweak ids from its own
  built-in list, or a list of single changes, such as "this service, this start type". That list comes as a file whose
  SHA-256 is part of the approved command, so it cannot be swapped afterwards, and the helper checks every entry against
  the protected areas again. It runs no scripts and no command text.
- **Games.** Frame times come from events Windows writes anyway. RemedyOs does not open a game's process.
- **Saved originals.** Machine-wide originals are stored in `HKLM\SOFTWARE\RemedyOs`, where only administrators can
  write. A backup file from outside is treated as untrusted: only values that Valorant Optimizer really used are taken.
- **Almost no network.** There is no telemetry and no download code. RemedyOs connects only for a delay test that you
  start, and for the update check, which asks GitHub for the newest version number. The check at the start is off unless
  you switch it on. Links open in your browser.
- **Releases** have SHA-256 checksums and a signed statement of where they were built.

## Known limits

- The portable version lies in a folder that your other programs can change. Someone who already runs code on your PC
  could replace the helper before you approve the administrator prompt. Put RemedyOs in a folder that only
  administrators can write to if this matters to you.
- The programs are not code-signed yet, so Windows SmartScreen may warn about them.
- When User Account Control is off, every program has full rights, RemedyOs too. The dashboard tells you.
