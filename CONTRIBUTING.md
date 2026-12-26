# Contributing

Start with the [roadmap](ROADMAP.md). It shows what is missing and in which order. For anything larger than a fix, open
an issue first.

## Rules for every tweak

1. It cites documentation from Microsoft or the hardware maker. A forum post or another tool is not a source.
2. It says honestly how good the evidence is: `Measured`, `Documented` or `Unmeasured`. A number needs the PC and the method.
3. Its current state can be read, its original can be saved, its result can be checked, and it can be undone.
4. It names the Windows builds and the hardware it is for, and is not offered elsewhere.
5. It never touches what [SECURITY.md](SECURITY.md) lists as protected.

Tweaks are data, in `src/RemedyOs.Optimization/catalog.json`. After a change, run `build/New-TweakList.ps1`. Never change the id of an existing one: saved originals
point to it. Placebo tweaks, registry cleaners, memory cleaners and timer hacks are not accepted.

## Code

- No button without a function, and no made-up value. If Windows does not provide a reading, show "not available".
- Do not copy code from projects under the GPL or AGPL. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- Write to Windows only through the engine, so that saving, checking and restoring always happen.
- Tests must not change the PC they run on. Use the sandbox or the in-memory registry.
- Warnings are errors.

Before a pull request, run the tests in [docs/BUILDING.md](docs/BUILDING.md), and say on which PC you tried it and
what you only tested with made-up hardware.
