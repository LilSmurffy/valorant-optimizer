# Security

## Report a problem

Please do not open a public issue. Use **Security > Report a vulnerability** on the GitHub page of this project. Only
the newest version gets fixes.

## What WinPulse protects

- **Protected areas.** Every registry write goes through one check. It refuses Defender, the firewall, Windows Update,
  Secure Boot, TPM, Memory Integrity and Core Isolation, driver signature checks, User Account Control, the recovery
  environment, Windows servicing, and the services of Vanguard, Easy Anti-Cheat and BattlEye.
- **Few rights.** The app runs without administrator rights. The helper that gets them accepts only tweak ids from its
  own built-in list. It runs no scripts and no command text.
- **Saved originals.** Machine-wide originals are stored in `HKLM\SOFTWARE\WinPulse`, where only administrators can
  write. A backup file from outside is treated as untrusted: only values that Valorant Optimizer really used are taken.
- **No network.** WinPulse makes no connections. It has no telemetry, update check or download code.
- **Releases** have SHA-256 checksums and a signed statement of where they were built.

## Known limits

- The portable version lies in a folder that your other programs can change. Someone who already runs code on your PC
  could replace the helper before you approve the administrator prompt. Put WinPulse in a folder that only
  administrators can write to if this matters to you.
- The programs are not code-signed yet, so Windows SmartScreen may warn about them.
- When User Account Control is off, every program has full rights, WinPulse too. The dashboard tells you.
