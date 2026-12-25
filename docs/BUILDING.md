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
| `dotnet test --project tests/RemedyOs.Tests -c Release` | Engine, recovery, rules, detection, import. Uses made-up PCs and in-memory settings | 3 s |
| `.\tests\ui\Test-App.ps1` | Uses every page of the real app once, in the sandbox. Do not click in the window | 35 s |
| `.\legacy\tests\Run-Tests.ps1` | The old PowerShell version | 2 s |

No test changes a Windows setting. The interface test reads every setting that a tweak can change before and
after, to make sure of that.

If PowerShell refuses to run a script, start it with `powershell -ExecutionPolicy Bypass -File <script>`.

## Package

```powershell
.\build\Publish.ps1
```

Runs the unit tests, then writes the portable ZIP and its checksum to `artifacts`. Add `-Architecture arm64` for ARM64.
It publishes nothing online.

## Measure

```powershell
.\tests\ui\Measure-App.ps1 -Exe .\artifacts\RemedyOs-x64\RemedyOs.exe
```

Always measure the packaged build and close other programs first. Put new numbers in the README together with the PC
they came from.

## Projects

| Project | Contains |
| --- | --- |
| `RemedyOs.Core` | Registry and power-plan access, hardware models, settings, log |
| `RemedyOs.Security` | What may never be changed, administrator rights |
| `RemedyOs.Hardware` | Detection and live readings |
| `RemedyOs.Gaming` | Game detection, Valorant logs |
| `RemedyOs.Recovery` | Saved originals, history, import and export |
| `RemedyOs.Optimization` | `catalog.json`, rules, the engine, advice |
| `RemedyOs.Benchmark` | Frame pacing, plan comparison |
| `RemedyOs.CLI` | `remedyos-cli.exe`, which is also the helper with administrator rights |
| `RemedyOs.UI` | The WinUI 3 app |

The app runs without administrator rights. For a machine-wide change it starts `remedyos-cli.exe` through the Windows
prompt and passes only tweak ids. The helper looks these up in its own built-in catalog, so nobody can hand it a
registry path, a value or a command.

## Release

Publishing always needs the owner.

1. Raise `VersionPrefix` or the suffix in `Directory.Build.props`, and update `CHANGELOG.md` and `ROADMAP.md`.
2. On GitHub, start **Actions > Prepare a release draft**. It tests, builds x64 and ARM64, signs the build origin and
   creates a *draft* that only maintainers can see.
3. Download the ZIP from the draft, compare its checksum, and start it.
4. Publish the draft by hand.

A pre-release does not become the *latest* release, so the old Valorant Optimizer download keeps working until the first
final version. Before that one, read "The install line that is already out there" in [MIGRATION.md](MIGRATION.md).
