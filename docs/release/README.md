# RS2 Campaign Monitor 2.0.0

**English** | [日本語](README_ja.md)

An unofficial local companion for Romancing SaGa 2: Revenge of the Seven (Steam). It displays period battles, Jump Points and quest information without editing campaign values or saves. Setup manages the Console Probe files and activation entry only after you confirm an action. Quest coverage is partial.

## Before use

The project code is MIT-licensed. This prebuilt package includes third-party binaries subject to separate terms. Read and agree to the applicable [third-party terms](THIRD-PARTY-TERMS.md) before use or redistribution. If you do not agree, do not use or redistribute the binary package containing the affected components. See [licenses and notices](THIRD-PARTY-NOTICES.md).

## Requirements

- Windows 11 25H2 x64 (build 26200) or later; an x86-64-v2 processor. Earlier OS versions are untested and unsupported.
- Steam PC edition of the game.
- Official [UE4SS 4.0.0](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v4.0.0), installed separately. This is the primary target. Official [3.0.1](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v3.0.1) has secondary support; equivalent final-candidate testing is not claimed. Derivative builds are outside scope.
- [.NET 11 Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/11.0), [Windows App Runtime 2.7 (x64)](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/downloads) and [Visual C++ Redistributable (x64)](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist). Neither PowerShell nor a .NET SDK is required for ordinary use.

## Installation and use

1. Extract the entire archive into a writable directory. Keep `app`, `data`, `mod`, `config.json`, `RS2Monitor.exe` and `RS2Monitor.pri` together.
2. Install UE4SS according to its official instructions. Close the game before installing or updating Console Probe.
3. Start `RS2Monitor.exe`. In Setup, select the game installation root containing `Game`, save the path and choose **Install** (or **Update** for a recognized existing installation) for Console Probe. Review the destination before confirming.
4. Start the game, load a save and press F6 to capture. Optional auto-capture is available. Use **Change** in Monitor to return to Setup.

For manual installation, place `mod/RS2ConsoleProbe` under `Game/Binaries/Win64/ue4ss/Mods` (4.0.0) or `Game/Binaries/Win64/Mods` (3.0.1), and enable `RS2ConsoleProbe : 1` in the corresponding `mods.txt` without disturbing other entries. Enable UE4SS log output. Use one loader layout at a time.

## Troubleshooting

UE4SS can cause instability independently of Monitor. Closing Monitor does not unload UE4SS. Check `Game/Binaries/Win64/ue4ss/UE4SS.log` (4.0.0) or `Game/Binaries/Win64/UE4SS.log` (3.0.1). For interrupted Console Probe operations, retain the backup and `pending.txt`; follow the recovery instructions in the [repository README](https://github.com/Lilychic/rs2-campaign-monitor#installation) before clearing the marker. Do not overwrite unknown changes or other mods.

## Project

Fork of [Galahaddruid/rs2-campaign-monitor](https://github.com/Galahaddruid/rs2-campaign-monitor), maintained by Lilychic. AI-assisted development; design direction and testing by the author. See the [repository](https://github.com/Lilychic/rs2-campaign-monitor) for source, detailed guidance and known limitations. No affiliation with the game publisher, developer or UE4SS project is implied. Copyright (c) 2026 RS2 Campaign Monitor contributors. See [LICENSE](LICENSE) and [third-party notices](THIRD-PARTY-NOTICES.md).
