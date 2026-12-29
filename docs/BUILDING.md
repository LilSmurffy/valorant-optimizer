# Build, test, measure, release

You need Windows 10 (2004) or newer and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Visual
Studio is optional: open `RemedyOs.slnx` with it if you like. NuGet downloads the packages on the first build.

## Build and start

```powershell
dotnet build RemedyOs.slnx -c Release
.\src\RemedyOs.UI\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\RemedyOs.exe --sandbox
```

## Test

| Command | What it does | Time |
| --- | --- | --- |
| `dotnet test --project tests/RemedyOs.Tests -c Release` | Engine, recovery, rules, detection, import. Uses made-up PCs and in-memory settings | 20 s |
| `.\tests\ui\Run-Tests.ps1` | Uses every page of the real app, in the sandbox. Runs on invisible desktops, so you can keep using the PC. `-Tests Apps,Games` runs only some parts, `-AtOnce 3` as many at the same time, `-Share 1/3` the first third for several PCs that share the work, `-Theme Light` everything in the light colors | 19 min |
| `.\build\Test-Signatures.ps1 -Path <folder>` | Files of other companies still carry the signature of their maker, and which ones have none | 10 s |
| `remedyos-cli.exe apps validate` | Compares every app in the list with Windows Package Manager. Goes online, installs nothing | 1 min |
| `.\tests\ui\Run-Tests.ps1 -Tests AllBenchmarks` | Presses "Run all tests" on the page Benchmarks. Puts full load on the processor and the graphics chips, so not while a game runs | 2 min |
| `.\tests\ui\Test-Frames.ps1` | Checks the frame times against a program with a known pace. Needs an administrator terminal | 15 s |
| `.\tests\Test-Installer.ps1 -Msi <file>` | Reads and unpacks an installer, and compares every file with the build. Installs nothing | 10 s |
| `.\tests\Test-Docs.ps1` | Links between the documents | 1 s |
| `.\legacy\tests\Run-Tests.ps1` | The old PowerShell version | 2 s |

None of these changes a Windows setting. The interface tests read every setting that a tweak can change before and after, to
make sure of that. On a Windows Server they expect that the cleanup offers nothing. `-Tests Rehearsal` goes through the presses of `Test-Real.ps1`, `-Tests Look` checks that
nothing sticks out of the window, and the parts `Pages1` to `Pages3` that everything has a name and can be reached with the keyboard. They keep their files in a folder of their own through the variable `REMEDYOS_SANDBOX_FOLDER`, which
only the sandbox looks at. If that folder has a file `sandbox.reg`, the sandbox starts with these registry values, in memory.
That is how damaged backups are tried out. A file `sandbox-drivers.json` does the same with devices and offers of drivers, `sandbox-releases.json` with new versions of RemedyOS, and `cleanup-journal.json` with a
cleanup that was cut off. The one trace a test leaves: Windows remembers the last folder used in a file
window.

### On a real Windows

`.\tests\ui\Test-Real.ps1` makes seven harmless changes through the app, checks each one with Windows' own tools, and
undoes it. Without `-ChangeThisPC` it only rehearses in the sandbox. Read its description first, and run it only on a PC
whose owner agreed. It needs an administrator terminal that does not belong to an app package: Windows can give such a
terminal, and everything started from it, a private copy of the user's registry. Changes there look real and are not.
Because of that, the script refuses to run in one, and asks a Windows service for a second opinion. It takes 3 minutes.

```powershell
.\tests\ui\Test-Real.ps1 -ChangeThisPC -Startup "<startup app>" -Adapter "<adapter that is not connected>"
```

`.\tests\Test-Installer.ps1 -Msi <file> -Install` really installs RemedyOS, starts it, repairs it, removes it, and checks
that saved originals, preferences and startup entries are as before. GitHub does this on a PC that is thrown away
afterwards. Add `-Newer <file>` with an installer of a higher version to test an update too.

The scripts in `tests/vm` go further. They apply every tweak that fits, clean Windows up and compare thousands of states before and after, end RemedyOS in the middle of
a change, install, update and remove apps, repair Windows, update from published older versions, let RemedyOS update itself, also to a version that does not start, and switch Smart App Control on. `Test-Look.ps1` changes the scale, text size,
contrast and animations of Windows, and uses the app with real keys and a real mouse. **They refuse to run anywhere but on the
throwaway PCs of GitHub,** where the workflow *Real changes on throwaway PCs* starts them.

If PowerShell refuses to run a script, start it with `powershell -ExecutionPolicy Bypass -File <script>`.

## Package

```powershell
.\build\Publish.ps1
```

Runs the unit tests, then writes the portable ZIP, the installer and their checksums to `artifacts`. Takes about 4 minutes.
Add `-Architecture arm64` for ARM64. It publishes nothing online. Without `-Release`, the version ends in the suffix of `Directory.Build.props`, such as `-alpha.1` or `-dev`. `-Step Programs`, `Packages`
and `Checksums` do one part each, so that the programs can be signed before they are packed.

- **Installer:** made with the [WiX Toolset](https://wixtoolset.org) 5 from NuGet, from the files in `build/installer`. It
  installs for all users in `Program Files` and adds one Start menu entry. It has no scripts, services or startup entries.
  WiX 5 gets no more fixes from its makers since February 2026. Newer versions come with a maintenance fee agreement, so
  changing is the owner's decision. WiX only runs while building, and nothing of it runs on the PC of a user.
- **Why not MSIX:** Windows installs an MSIX only with a trusted signature, and gives such apps a private copy of parts of
  the registry. RemedyOS needs the real one.
- **Same input, same output:** the SDK, all packages and the GitHub actions are pinned, and the compiler is set to give the
  same result for the same source. The ZIP and the installer still differ from build to build, because they contain the time.
- **Signatures.** Libraries of other companies are packed exactly as their makers signed them. Only the code of RemedyOS is compiled ahead of
  time, because that would destroy a signature. The programs of RemedyOS itself are **not signed yet**. Until then, checksums and
  GitHub's signed build origin show where a file comes from. Neither is a publisher signature.

### Switching signing on

Signing needs a certificate in the owner's name. The release workflow is ready for
[Artifact Signing](https://learn.microsoft.com/azure/artifact-signing/) by Microsoft, which keeps the key, so that no secret is in this repository. It was
**never run**, because there is no account yet. Set these as *variables* of the repository, and allow the workflow to sign in with OpenID Connect:

`SIGNING_ACCOUNT`, `SIGNING_PROFILE`, `SIGNING_ENDPOINT`, `SIGNING_PUBLISHER` (the name in the certificate), `SIGNING_CLIENT_ID`,
`SIGNING_TENANT_ID`, `SIGNING_SUBSCRIPTION_ID`

The order is then: build, sign and time-stamp the programs, pack them, sign the installer, verify every signature, write the checksums, and only
then the statement about the build origin. If one signature is missing or has another name, nothing is published. The installer then no longer
stops on PCs with Smart App Control.

After changing `catalog.json`, run `.\build\New-TweakList.ps1`. It writes [TWEAKS.md](TWEAKS.md), and a unit test compares them. The same with `cleanup.json`,
`.\build\New-CleanupList.ps1` and [CLEANUP.md](CLEANUP.md). The plans in [examples](examples/cleanup-plan.txt) are written by the unit tests when the variable
`REMEDYOS_WRITE_SAMPLES` is 1.

## GitHub workflows

| Workflow | Starts | Does |
| --- | --- | --- |
| [Build and test](../.github/workflows/build.yml) | On each push and pull request | Unit and legacy tests, links, packages for x64 and ARM64. Then it installs, starts, repairs and removes them on new PCs |
| [App catalog](../.github/workflows/catalog.yml) | Every week, by hand, and when the App Center changes | Compares all apps in the list with Windows Package Manager, on x64 and ARM64 |
| [Real changes on throwaway PCs](../.github/workflows/real.yml) | By hand, and on branches called `test/…` | The scripts in `tests/vm`, and all window tests, shared between three PCs each, on Windows Server 2025, Server 2022 and Windows 11 on ARM64. Keeps the pictures for a week |
| [Prepare a release draft](../.github/workflows/release.yml) | Only by hand | Tests and packages for x64 and ARM64, signs if that is set up, then a *draft* of a release |

GitHub's x64 PCs run Windows Server 2025 or 2022, and the ARM64 ones Windows 11 Enterprise 25H2. There is no x64 PC with Windows 11.

When the app crashes in a window test, the output names a memory dump in the temporary folder. It can hold private things of that PC, so
look at it there and do not share it. With `-Screenshots`, a failed step also leaves a picture.

## Measure

```powershell
powershell -ExecutionPolicy Bypass -File tests\ui\Measure-App.ps1 -Exe artifacts\RemedyOs-x64\RemedyOs.exe
```

The script needs Windows PowerShell, which is why the command names it. Always measure the packaged build and close other
programs first. Put new numbers in [BENCHMARKS.md](BENCHMARKS.md) together with the PC they came from.

## Projects

How they work together is in [ARCHITECTURE.md](ARCHITECTURE.md).

| Project | Contains |
| --- | --- |
| `RemedyOs.Core` | Registry and power-plan access, hardware models, settings, log |
| `RemedyOs.Security` | What may never be changed, administrator rights |
| `RemedyOs.Hardware` | Detection and live readings |
| `RemedyOs.Gaming` | Game detection, Valorant logs |
| `RemedyOs.Recovery` | Saved originals, history, import and export |
| `RemedyOs.Management` | Services, tasks, startup, features, apps, network, storage, page file, snapshots, restore points, Windows' own tools and repairs, downloads, updates of RemedyOS |
| `RemedyOs.Packages` | App Center: `apps.json`, Windows Package Manager, the queue, lists of apps, installer files |
| `RemedyOs.Optimization` | `catalog.json`, rules, the engine, profiles, game sessions. `Cleanup` with `cleanup.json`, planner, batch and journal. `Drivers` with the search, the judge and the transaction |
| `RemedyOs.Diagnostics` | Health, recommendations, Bad Tweak Detector, snapshots of measurements, crashes |
| `RemedyOs.Benchmark` | Synthetic tests, frame times, comparisons |
| `RemedyOs.CLI` | `remedyos-cli.exe`, which is also the helper with administrator rights |
| `RemedyOs.UI` | The WinUI 3 app |

The app runs without administrator rights. For a machine-wide change it starts `remedyos-cli.exe` through the Windows
prompt and passes tweak ids, which the helper looks up in its own built-in catalog, or a file with single changes and
its SHA-256. The helper checks each change against the protected areas itself. Nobody can hand it a command.

## Release

Publishing always needs the owner.

1. Raise `VersionPrefix` in `Directory.Build.props`, or set `VersionSuffix` for a preview, and update `CHANGELOG.md` and `ROADMAP.md`. Replace
   "not released" in the changelog with the date. The text of the release comes from there, and without a date nothing is
   built. `.\build\Get-ReleaseNotes.ps1` shows it.
2. On GitHub, start **Actions > Prepare a release draft**. It tests, builds x64 and ARM64, tries the installer, signs the
   build origin and creates a *draft* that only maintainers can see. Tick "Final version" only for a version without
   "alpha". It stops if the version was released before.
3. Download the files of the draft into an empty folder, check them with `.\build\Test-Checksums.ps1 <folder>`, and
   install and start RemedyOS once.
4. Publish the draft by hand.
5. Afterwards, set `VersionSuffix` to `dev`, so that no later build looks like the published one, and add the new tag to the older versions in
   `tests/vm/Test-Upgrade.ps1`. The next preview counts on from the last one, such as `alpha.3` after `alpha.2`.

Going back: delete a draft, or mark a published release as a pre-release, so that it is no longer the latest one. Never
change the files of a published version. Release a new one instead.

Publishing a final version makes it the *latest* release. What that means for the old install line of Valorant Optimizer is in
[MIGRATION.md](MIGRATION.md#the-install-line-that-is-already-out-there).
