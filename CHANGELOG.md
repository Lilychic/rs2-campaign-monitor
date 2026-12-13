# Changelog

**English** | [日本語](CHANGELOG_ja.md)

## 2.0.0

### Changes

- Set the supported OS to Windows 11 25H2 x64 (build 26200) and later. Earlier versions are untested and outside support. The technical minimum OS remains undetermined.
- Migrated Setup and Monitor from Windows Forms to a single WinUI 3 project. The light Concept UI groups battle counters and the tracked quest into cards and keeps technical details in a foldout.
- Added whole-window transparency from 0% to 70% in 5% steps, independent of always-on-top. Each entry to Monitor starts opaque.
- Adopted framework-dependent, unpackaged distribution targeting .NET 11 and Windows App SDK 2.7 for win-x64. Replaced the umbrella Windows App SDK reference with the WinUI and Runtime component packages, removing unused AI, ML, Search, Widgets and DWrite package dependencies.
- Reorganized the distribution around the root RS2Monitor.exe, with application dependencies in app, runtime data in data and Console Probe in mod. The public binary package starts directly from the executable and does not require PowerShell or a .NET SDK for ordinary use.
- Integrated Console Probe installation, update and uninstallation into Setup, including installation-layout detection, status reporting, confirmation, validation, backups and recovery safeguards. UE4SS itself remains a separately installed prerequisite.
- The source build and launch scripts officially support stable PowerShell 7.6 LTS and later. Unsupported versions receive a warning and execution continues. The source launcher prefers pwsh.exe, falls back to Windows PowerShell only when pwsh.exe is absent, and uses Run.ps1 as its launch path.
- The source build tests the staged application before switching dist, preserves the bytes of an existing config.json and retains the previous distribution. The source launcher rejects older self-contained distributions.
- Updated English and Japanese documentation, included applicable third-party license terms and original notices, and added copyright metadata to the application binaries.
- The final binary ZIP contains 42 product files and 13 user-facing documents. Source files and source-build launchers are distributed separately.

### Validation

- The committed WinUI 3 migration passed independent review and follow-up fixes, clean build, integrated SelfTest, GUI acceptance and live integration testing with UE4SS 3.0.1.
- Earlier development checks covered configuration preservation, distribution migration, recovery gates, launcher shell selection and exit-code propagation.
- An earlier framework-dependent candidate was tested in a runtime-only VM without a .NET SDK. Missing-runtime guidance and normal Setup startup after runtime installation were confirmed.
- The final functional candidate passed automated tests, independent review, representative GUI acceptance and live Console Probe loading and capture with official UE4SS 4.0.0.
- The final distribution build passed the distribution contract tests and integrated SelfTest using PowerShell 7.6.11 and .NET SDK 11.0.100. Build identity, copyright metadata and the hashes of all 28 third-party DLLs were verified.
- The final ZIP was independently verified against the accepted build and approved documentation. All 55 files matched the expected paths, lengths and SHA-256 hashes, including the original license and notice texts.

### Compatibility and known limitations

- The prebuilt package requires .NET 11 Runtime (x64), Windows App Runtime 2.7 (x64), and Visual C++ Redistributable (x64). An x86-64-v2 compatible processor is required.
- Official UE4SS 4.0.0 is the primary target. Official 3.0.1 remains a secondary compatibility target; equivalent final-candidate live testing is not claimed. Derivative builds are outside scope.
- Quest coverage remains partial. Monitor does not edit campaign values or save data. Confirmed Console Probe management operations modify the relevant mod files and activation entry.
- Automatic recovery after forced termination or power loss is not guaranteed. The normal-close suppression behavior during an active management operation was reviewed but was not demonstrated in a controlled live test.
- The runtime-only VM test used an earlier framework-dependent candidate. It was not repeated with the final packaged binaries.
- Third-party binary components remain subject to their applicable license terms. See the README, THIRD-PARTY-TERMS.md and THIRD-PARTY-NOTICES.md.

## 1.1.1

### Changed

- Migrate the target framework from .NET 9 to .NET 11.
- Use a supported .NET runtime for self-contained Windows x64 builds.
- Update SDK requirements and document the .NET 11 hardware and operating system requirements.
- Retain the Windows Forms interface, Lua reader and snapshot schema version 2 without functional changes.
- Separate the UE4SS entry point from the Lua capture implementation.
- Standardize Lua module filenames and preserve shared path resolution and dynamic diagnostic exporter loading.
- Standardize Japanese Markdown documentation filenames using the `_ja.md` suffix.

### Validation

- Build and automated regression tests passed using .NET SDK 11.0.100 and runtime 11.0.0.
- Verified existing UE4SS 3.0.1 and 4.0.0 log handling.
- Completed reported live regression checks with UE4SS 3.0.1 and 4.0.0.
- Passed targeted live regression checks after the Lua module refactoring with UE4SS 4.0.0 and compatibility smoke tests with UE4SS 3.0.1.
- Verified Lua initialization, capture output and completion of both diagnostic exports using the corresponding UE4SS logs.

### Compatibility

- Windows x64 builds require x86-64-v2 instruction set support.
- Existing timing limitations and UE4SS compatibility restrictions remain applicable.

### Known limitations

- The optional F7 diagnostic exporter may report an error when a class default object cannot be obtained. This behavior was also observed before the Lua module refactoring. Export completion does not guarantee that all investigation data is available.

## 1.1.0

### Added

- Fractional timestamp display with two fractional digits for UE4SS logs containing fractional seconds.
- Millisecond-resolution timestamp preservation in the snapshot model.
- Measurement of elapsed time between consecutive automatic capture starts using Lua's `os.clock()`.
- Measured capture interval display, independently of the requested capture interval.
- Regression tests for timestamp preservation, measured intervals, legacy compatibility and monitor display.
- Japanese documentation and bilingual contribution guidelines.
- Technical documentation of the time-source investigation and deferred timing approaches.

### Changed

- Retain whole-second timestamp display for logs without fractional timestamps.
- Extend snapshot schema version 2 with optional timestamp and measured interval fields while preserving backward compatibility.
- Document the distinction between capture start time, log output time and GUI refresh timing.

### Validation

- Passed automated regression tests and live tests with UE4SS 3.0.1 and 4.0.0.
- Verified measured intervals during automatic capture, interval changes, and capture restart.
- Verified correlation between monitor output, UE4SS logs and OBS recordings.
- Verified recovery after loading a different save.

### Known limitations

- UE4SS 3.0.1 log timestamps retain whole-second resolution.
- Displayed log timestamps do not necessarily represent the actual capture start time.
- Automatic capture scheduling remains approximate.
- The monitor polls the latest capture every 500 ms and may not display intermediate captures.
- No independent clock calibration or log-output delay compensation is applied.
- Long-duration timing stability and absolute timestamp accuracy have not been independently verified.

## 1.0.0-compat.1

First compatibility update of the Lilychic fork, based on the upstream 1.0 release.

### Added

- Support for the UE4SS 4.0.0 installation layout alongside the legacy UE4SS 3.0.1 layout.
- Monitor version identification in the window title.
- Monitor version, Git revision and build working-tree state in technical details.
- UE4SS version and log timezone detection and display.
- Regression tests for installation layouts, log formats and timezone handling.

### Fixed

- Resolve reader and capture-control paths for both UE4SS installation layouts.
- Accept UE4SS log timestamps containing fractional seconds.
- Interpret log timestamps using declared timezone metadata while preserving legacy UTC handling.
- Report unsupported timezone identifiers and invalid or ambiguous timestamps.
- Report reader errors during automatic capture.

### Changed

- Read bounded log headers in addition to the existing bounded log tail.
- Update installation, compatibility and troubleshooting documentation.
- Retain the existing .NET 9 target framework while allowing builds with the tested .NET 10 SDK.

### Known limitations

- Capture timestamps are still stored and displayed with second-level resolution.
- Automatic capture timing remains approximate.
- GUI refresh timing is independent of the requested capture interval.
- Other UE4SS versions and custom installation layouts are not verified.

## 1.0.0

- Read-only Windows companion with period battles, current Jump Points and tracked quest metadata.
- Optional automatic capture with reduced lookup work and buffered logging, tested in-game by the author.
- Configurable game folder with startup validation and a setup screen.
- English interface, collapsible technical details and a separate UE4SS Lua reader.
- Generation-count research is documented for future versions; no campaign editing is included.
