# Third-party notices

RemedyOS itself is under the [MIT License](LICENSE). A release also contains the software below. The full licence
texts are in the `licenses` folder of each release.

| Software | Version | Licence |
| --- | --- | --- |
| .NET runtime, System.Management, System.CodeDom, System.CommandLine, Microsoft.Extensions.DependencyInjection | 10.0 (System.CommandLine 2.0) | MIT |
| CommunityToolkit.Mvvm | 8.4.2 | MIT |
| Windows App SDK (WinUI 3, Base, Foundation, InteractiveExperiences) | 2.7.2 | Microsoft Software License Terms. Its files may be distributed with an application |
| Windows Package Manager interface (Microsoft.WindowsPackageManager.ComInterop) | 1.29.380 | MIT |
| Simple Icons: outlines of app logos in the App Center | 16.42.0 | CC0 1.0. The logos themselves belong to their owners |
| CMU Typewriter Text, a font of the family Computer Modern Unicode by Andrey V. Panov, after the fonts of Donald E. Knuth and others. Unchanged, apart from the name of its file | 0.7.0 | SIL Open Font License 1.1, also next to the font in `Assets\Fonts` |
| WebView2 SDK (comes with WinUI 3, RemedyOS does not use it) | 1.0.3719.77 | Microsoft, BSD style |

Used for building and testing only, not part of a release: xunit.v3 (Apache-2.0), Windows SDK Build Tools (Microsoft).
The installer is made with the WiX Toolset 5.0.2 (MS-RL). It contains WiX's standard pages and texts, but no program of it.

The Windows App SDK terms do not allow its files to become subject to a licence that requires source disclosure.
Please keep this in mind before adding code under the GPL or a similar licence.

## Projects that were studied

These were read as technical references. **No code, text, data, pictures or layouts were copied from them**, and each setting
in RemedyOS cites the original vendor documentation instead.

The developers of ZOICWARE and AutoOS allowed the use of their public projects as references, on the condition that they are
not copied one-to-one. Thank you! What was looked at, what RemedyOS does differently, and what it leaves out is written down in
[docs/REFERENCE-AUDIT.md](docs/REFERENCE-AUDIT.md).

| Project | Licence |
| --- | --- |
| [nohuto/win-config](https://github.com/nohuto/win-config), [nohuto/regkit](https://github.com/nohuto/regkit) | AGPL-3.0 |
| [nohuto/gpu-oc-uv](https://github.com/nohuto/gpu-oc-uv), [nohuto/game-tools](https://github.com/nohuto/game-tools), [nohuto/app-guides](https://github.com/nohuto/app-guides) | GPL-3.0 |
| [hellzerg/optimizer](https://github.com/hellzerg/optimizer) | GPL-3.0 |
| [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | MPL-2.0 |
| [ChrisTitusTech/winutil](https://github.com/ChrisTitusTech/winutil), [Raphire/Win11Debloat](https://github.com/Raphire/Win11Debloat), [farag2/Sophia-Script-for-Windows](https://github.com/farag2/Sophia-Script-for-Windows) | MIT |
| [builtbybel/CrapFixer](https://github.com/builtbybel/CrapFixer), [Orbmu2k/nvidiaProfileInspector](https://github.com/Orbmu2k/nvidiaProfileInspector) | MIT |
| [undergroundwires/privacy.sexy](https://github.com/undergroundwires/privacy.sexy) | AGPL-3.0 |
| [HawaiiBeach/TinyNvidiaUpdateChecker](https://github.com/HawaiiBeach/TinyNvidiaUpdateChecker) | GPL-3.0 |
| [PresentMon](https://github.com/GameTechDev/PresentMon) | MIT |

Windows, Valorant, Steam and all other product names belong to their owners. RemedyOS is not affiliated with them.
