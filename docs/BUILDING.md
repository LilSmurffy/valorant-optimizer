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
| `dotnet test --project tests/RemedyOs.Tests -c Release` | Engine, recovery, rules, detection, import. Uses made-up PCs and in-memory settings | 10 s |
| `.\tests\ui\Run-Tests.ps1` | Uses every page of the real app, in the sandbox. Runs on invisible desktops, so you can keep using the PC. `-Tests Apps,Games` runs only some parts | 5 min |
| `.\tests\ui\Run-Tests.ps1 -Tests AllBenchmarks` | Presses "Run all tests" on the Benchmark page. Puts full load on the processor and the graphics chips, so not while a game runs | 2 min |
| `.\tests\ui\Test-Frames.ps1` | Checks the frame times against a program with a known pace. Needs an administrator terminal | 15 s |
| `.\legacy\tests\Run-Tests.ps1` | The old PowerShell version | 2 s |

None of these changes a Windows setting. The interface tests read every setting that a tweak can change before and after, to
make sure of that. They keep their files in a folder of their own through the variable `REMEDYOS_SANDBOX_FOLDER`, which
only the sandbox looks at. If that folder has a file `sandbox.reg`, the sandbox starts with these registry values, in memory.
That is how damaged backups are tried out. The one trace a test leaves: Windows remembers the last folder used in a file
window.

### On a real Windows

`.\tests\ui\Test-Real.ps1` makes seven harmless changes through the app, checks each one with Windows' own tools, and
undoes it. Without `-ChangeThisPC` it only rehearses in the sandbox. Read its description first, and run it only on a PC
whose owner agreed. It needs an administrator terminal that does not belong to an app package: Windows can give such a
terminal, and everything started from it, a private copy of the user's registry. Changes there look real and are not.
Because of that, the script refuses to run in one, and asks a Windows service for a second opinion. It takes 5 minutes.

```powershell
.\tests\ui\Test-Real.ps1 -ChangeThisPC -Startup "<startup app>" -Adapter "<adapter that is not connected>"
```

If PowerShell refuses to run a script, start it with `powershell -ExecutionPolicy Bypass -File <script>`.

## Package

```powershell
.\build\Publish.ps1
```

Runs the unit tests, then writes the portable ZIP and its checksum to `artifacts`. Add `-Architecture arm64` for ARM64.
It publishes nothing online.

## Measure

```powershell
powershell -ExecutionPolicy Bypass -File tests\ui\Measure-App.ps1 -Exe artifacts\RemedyOs-x64\RemedyOs.exe
```

The script needs Windows PowerShell, which is why the command names it. Always measure the packaged build and close other programs first. Put new numbers in the README together with the PC
they came from.

## Projects

| Project | Contains |
| --- | --- |
| `RemedyOs.Core` | Registry and power-plan access, hardware models, settings, log |
| `RemedyOs.Security` | What may never be changed, administrator rights |
| `RemedyOs.Hardware` | Detection and live readings |
| `RemedyOs.Gaming` | Game detection, Valorant logs |
| `RemedyOs.Recovery` | Saved originals, history, import and export |
| `RemedyOs.Management` | Services, tasks, startup, features, apps, network, storage, page file, snapshots, restore points |
| `RemedyOs.Optimization` | `catalog.json`, rules, the engine, game sessions, advice |
| `RemedyOs.Benchmark` | Synthetic tests, frame times, comparisons |
| `RemedyOs.CLI` | `remedyos-cli.exe`, which is also the helper with administrator rights |
| `RemedyOs.UI` | The WinUI 3 app |

The app runs without administrator rights. For a machine-wide change it starts `remedyos-cli.exe` through the Windows
prompt and passes tweak ids, which the helper looks up in its own built-in catalog, or a file with single changes and
its SHA-256. The helper checks each change against the protected areas itself. Nobody can hand it a command.

## Release

Publishing always needs the owner.

1. Raise `VersionPrefix` or the suffix in `Directory.Build.props`, and update `CHANGELOG.md` and `ROADMAP.md`.
2. On GitHub, start **Actions > Prepare a release draft**. It tests, builds x64 and ARM64, signs the build origin and
   creates a *draft* that only maintainers can see.
3. Download the ZIP from the draft, compare its checksum, and start it.
4. Publish the draft by hand.

A pre-release does not become the *latest* release, so the old Valorant Optimizer download keeps working until the first
final version. Before that one, read "The install line that is already out there" in [MIGRATION.md](MIGRATION.md).
