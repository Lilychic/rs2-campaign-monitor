param([switch]$LoadHelpers, [switch]$PowerShellSupportChecked)

$ErrorActionPreference = 'Stop'

# Shared with Run.ps1 so both entry points check the same paths and payload.
function Test-PlainPath([string]$Path, [bool]$Directory) {
    try { $attributes = [IO.File]::GetAttributes($Path) }
    catch [IO.FileNotFoundException] { return $false }
    catch [IO.DirectoryNotFoundException] { return $false }

    if (($attributes -band [IO.FileAttributes]::ReparsePoint) -or
        ([bool]($attributes -band [IO.FileAttributes]::Directory) -ne $Directory)) {
        throw "Unexpected path type or reparse point: $Path"
    }
    return $true
}

function Assert-DirectoryChain([string]$Path) {
    $dir = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $dir) {
        if (-not (Test-PlainPath $dir.FullName $true)) { throw "Missing directory: $($dir.FullName)" }
        $dir = $dir.Parent
    }
}

function Assert-PlainTree([string]$Path) {
    if (-not (Test-PlainPath $Path $true)) { throw "Missing directory: $Path" }
    foreach ($entry in ([IO.DirectoryInfo]::new($Path)).EnumerateFileSystemInfos()) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reparse point in distribution: $($entry.FullName)"
        }
        if ($entry.Attributes -band [IO.FileAttributes]::Directory) { Assert-PlainTree $entry.FullName }
    }
}

function Assert-NoPendingBuild([string]$Marker) {
    if (Test-PlainPath $Marker $false) {
        throw "Build in progress or recovery required. Inspect $Marker before launching or rebuilding."
    }
}

# The mutex closes the gap between Run's last marker check and process creation.
# The on-disk marker also survives termination and identifies the recovery paths.
function Enter-MonitorGate([string]$Root) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $key = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Root.ToUpperInvariant())) }
    finally { $sha.Dispose() }
    $mutex = [Threading.Mutex]::new($false, ('Global\RS2Monitor-' + [BitConverter]::ToString($key)))
    try {
        try { $acquired = $mutex.WaitOne(0) }
        catch [Threading.AbandonedMutexException] { $acquired = $true }
        if (-not $acquired) { throw "Another build or launch is active. Check $Root\artifacts\build.pending." }
        return $mutex
    } catch {
        $mutex.Dispose()
        throw
    }
}

function Assert-Distribution([string]$Directory) {
    Assert-PlainTree $Directory

    $app = Join-Path $Directory 'app'
    $runtimePath = Join-Path $app 'RS2Monitor.runtimeconfig.json'
    if (-not (Test-PlainPath $runtimePath $false)) {
        throw "Missing runtime configuration: $runtimePath"
    }

    $runtime = [IO.File]::ReadAllText($runtimePath) | ConvertFrom-Json
    $options = $runtime.runtimeOptions

    if ($options.includedFrameworks) {
        throw 'This distribution is not framework-dependent. Run scripts/Build.ps1 explicitly to migrate.'
    }

    $frameworks = @(
        $options.framework
        $options.frameworks
    ) | Where-Object { $_ }

    if (@($frameworks).Count -ne 1 -or
        $frameworks.name -ne 'Microsoft.NETCore.App' -or
        $frameworks.version -notmatch '^11\.') {
        throw 'Expected a framework-dependent .NET 11 distribution.'
    }

    $appAssets = @(
        'RS2Monitor.dll',
        'RS2Monitor.deps.json', 'RS2Monitor.runtimeconfig.json',
        'config.example.json', 'WinRT.Runtime.dll',
        'Microsoft.Windows.SDK.NET.dll', 'Microsoft.WinUI.dll',
        'Microsoft.WindowsAppRuntime.Bootstrap.dll',
        'Microsoft.WindowsAppRuntime.Bootstrap.Net.dll',
        'Microsoft.Web.WebView2.Core.dll'
    )

    # The win-x64 publish flattens these managed and native dependency
    # assets into the application directory.
    $depsPath = Join-Path $app 'RS2Monitor.deps.json'
    if (-not (Test-PlainPath $depsPath $false)) {
        throw "Missing dependency configuration: $depsPath"
    }

    $deps = [IO.File]::ReadAllText($depsPath) | ConvertFrom-Json
    $targetName = $deps.runtimeTarget.name
    if (-not $targetName -or $targetName -notmatch '/win-x64$') {
        throw 'Expected win-x64 dependency target.'
    }

    $target = $deps.targets.PSObject.Properties[$targetName]
    if ($null -eq $target) {
        throw 'Missing runtime dependency target.'
    }

    foreach ($library in $target.Value.PSObject.Properties) {
        foreach ($kind in @('runtime', 'native')) {
            $assets = $library.Value.PSObject.Properties[$kind]
            if ($null -ne $assets) {
                foreach ($asset in $assets.Value.PSObject.Properties) {
                    $name = [IO.Path]::GetFileName($asset.Name)
                    if ($name -and $name -ne '_._') {
                        $appAssets += $name
                    }
                }
            }
        }
    }

    $required = @('RS2Monitor.exe', 'RS2Monitor.pri', 'data\quest-event-index.json')
    $probeNames = @('main.lua', 'rs2_common_paths.lua', 'rs2_console_probe.lua',
        'rs2_export_investigation.lua', 'rs2_export_quests.lua')
    $probeRelative = 'mod\RS2ConsoleProbe\scripts'
    foreach ($name in $probeNames) { $required += "$probeRelative\$name" }
    foreach ($name in ($appAssets | Sort-Object -Unique)) {
        $required += "app\$name"
    }
    $locations = @{}
    foreach ($relativePath in $required) {
        $file = Join-Path $Directory $relativePath
        if (-not (Test-PlainPath $file $false) -or
            ([IO.FileInfo]::new($file)).Length -eq 0) {
            throw "Missing or empty distribution asset: $file"
        }
        $locations[[IO.Path]::GetFileName($file)] = [IO.Path]::GetFullPath($file)
    }
    $probeSource = Join-Path ([IO.Directory]::GetParent($PSScriptRoot).FullName) $probeRelative
    Assert-DirectoryChain $probeSource
    foreach ($name in $probeNames) {
        $sourceFile = Join-Path $probeSource $name
        if (-not (Test-PlainPath $sourceFile $false)) { throw "Missing probe source: $sourceFile" }
        $expected = [IO.File]::ReadAllBytes($sourceFile)
        $actual = [IO.File]::ReadAllBytes($locations[$name])
        if (-not [Collections.StructuralComparisons]::StructuralEqualityComparer.Equals($expected, $actual)) {
            throw "Console Probe content mismatch: $name"
        }
    }
    foreach ($branch in @('mod', 'mod\RS2ConsoleProbe', $probeRelative)) {
        $allowed = switch ($branch) {
            'mod' { 'RS2ConsoleProbe' }
            'mod\RS2ConsoleProbe' { 'scripts' }
            default { $probeNames }
        }
        foreach ($entry in ([IO.DirectoryInfo]::new((Join-Path $Directory $branch))).EnumerateFileSystemInfos()) {
            if ($entry.Name -cnotin $allowed) { throw "Unexpected Console Probe asset: $($entry.FullName)" }
        }
    }
    # Setup accepts absent or empty settings. A settings file belongs only at the root.
    $config = Join-Path $Directory 'config.json'
    [void](Test-PlainPath $config $false)
    $locations['config.json'] = [IO.Path]::GetFullPath($config)
    $appPrefix = [IO.Path]::GetFullPath($app) + [IO.Path]::DirectorySeparatorChar

    $forbidden = @(
        'hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll',
        'clrjit.dll', 'System.Private.CoreLib.dll',
        'Microsoft.ui.xaml.dll', 'Microsoft.WindowsAppRuntime.dll',
        'onnxruntime.dll', 'DirectML.dll'
    )

    foreach ($file in ([IO.DirectoryInfo]::new($Directory)).EnumerateFiles(
        '*', [IO.SearchOption]::AllDirectories
    )) {
        if ($file.Name -in $forbidden) {
            throw "Unexpected bundled runtime or excluded asset: $($file.FullName)"
        }
        if ($locations.ContainsKey($file.Name)) {
            if ($file.FullName -eq $locations[$file.Name]) { continue }
            throw "Misplaced distribution asset: $($file.FullName)"
        }
        if ($file.Extension -in @('.dll', '.exe', '.pri', '.winmd', '.xbf', '.pdb') -and
            -not $file.FullName.StartsWith($appPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Misplaced distribution asset: $($file.FullName)"
        }
    }
}

function Write-PowerShellSupportWarning {
    $version = $PSVersionTable.PSVersion
    if ($PSVersionTable.PSEdition -ne 'Core' -or $version.Major -lt 7 -or
        ($version.Major -eq 7 -and $version.Minor -lt 6) -or $version.PreReleaseLabel) {
        Write-Warning "PowerShell $version is outside official support. Use stable PowerShell 7.6 LTS or later. Continuing." -WarningAction Continue
    }
}

if ($LoadHelpers) { return }
if (-not $PowerShellSupportChecked) { Write-PowerShellSupportWarning }

function Get-ConfigHash([string]$Path) {
    if (-not (Test-PlainPath $Path $false)) { return $null }
    $stream = [IO.File]::OpenRead($Path)
    try { return (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
    finally { $stream.Dispose() }
}

function Assert-MonitorStopped {
    $processes = [Diagnostics.Process]::GetProcessesByName('RS2Monitor')
    try {
        if ($processes.Length -gt 0) {
            throw "Close RS2Monitor before switching distributions (PID $($processes.Id -join ', '))."
        }
    } finally {
        foreach ($process in $processes) { $process.Dispose() }
    }
}

function Invoke-StagedSelfTest([string]$Directory, [string]$Diagnostics, [ref]$KeepMarker) {
    $state = 'Not started.'
    $testProcess = $null
    try {
        [void](New-Item -ItemType Directory -Path $Diagnostics)
        Assert-DirectoryChain $Diagnostics
        $info = [Diagnostics.ProcessStartInfo]::new()
        $info.FileName = Join-Path $Directory 'RS2Monitor.exe'
        $info.WorkingDirectory = $Diagnostics
        $info.Arguments = '--self-test'
        $info.UseShellExecute = $false
        $info.EnvironmentVariables.Remove('RS2_TEST_PREVIEW')
        $info.EnvironmentVariables.Remove('RS2_SETUP_PREVIEW')
        $info.EnvironmentVariables['TEMP'] = $Diagnostics
        $info.EnvironmentVariables['TMP'] = $Diagnostics

        $testProcess = [Diagnostics.Process]::new()
        $testProcess.StartInfo = $info
        # Start can throw before the caller knows whether a child exists.
        $state = 'Launch outcome unknown. Exit unconfirmed.'
        $KeepMarker.Value = $true
        if (-not $testProcess.Start()) { throw 'Start returned no associated process.' }

        $state = 'Exit unconfirmed.'
        $failure = $null
        try {
            if (-not $testProcess.WaitForExit(120000)) { $failure = 'Timed out after 120 seconds.' }
        } catch {
            $failure = "Initial wait failed: $($_.Exception.Message)"
        }
        if ($null -ne $failure) {
            # The child may exit between the timeout and Kill. Confirm on the same Process.
            $state = "$failure Exit unconfirmed."
            try { $testProcess.Kill() }
            catch { $state += " Termination attempt failed: $($_.Exception.Message)" }
            if (-not $testProcess.WaitForExit(10000)) { throw 'Exit was not confirmed within 10 seconds.' }
        }

        $KeepMarker.Value = $false
        $state = "$failure Exit confirmed.".Trim()
        $exitCode = $testProcess.get_ExitCode()
        if ($null -ne $failure -or $exitCode -ne 0) { throw "Exit code: $exitCode." }
    } catch {
        throw "Staged SelfTest failed. $state $($_.Exception.Message) | diagnostics: $Diagnostics"
    } finally {
        if ($null -ne $testProcess) { $testProcess.Dispose() }
    }
}

if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or -not [Environment]::Is64BitOperatingSystem) {
    throw 'Building the win-x64 monitor requires 64-bit Windows.'
}
Assert-DirectoryChain $PSScriptRoot
$root = [IO.Directory]::GetParent($PSScriptRoot).FullName
$project = Join-Path $root 'src\RS2Monitor\RS2Monitor.csproj'
$dist = Join-Path $root 'dist'
$artifacts = Join-Path $root 'artifacts'
$marker = Join-Path $artifacts 'build.pending'
$work = Join-Path $artifacts ('build-' + [Guid]::NewGuid().ToString('N'))
$publish = Join-Path $work 'publish'
$staging = Join-Path $work 'staging'
$stagedExe = Join-Path $staging 'RS2Monitor.exe'
$backup = Join-Path $work 'previous-dist'
$oldConfig = Join-Path $dist 'config.json'
$newConfig = Join-Path $staging 'config.json'
$markerStream = $null
$switchStarted = $false
$keepSelfTestMarker = $false
$verified = $false
$gate = Enter-MonitorGate $root
try {
    if (-not (Test-PlainPath $artifacts $true)) { [void][IO.Directory]::CreateDirectory($artifacts) }
    Assert-DirectoryChain $artifacts
    Assert-NoPendingBuild $marker
    $markerStream = [IO.File]::Open($marker, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    $paths = "Build PID $PID | dist: $dist | staging: $staging | raw publish: $publish | previous dist (if any): $backup"
    $bytes = [Text.Encoding]::UTF8.GetBytes($paths + [Environment]::NewLine)
    $markerStream.Write($bytes, 0, $bytes.Length)
    $markerStream.Flush($true)

    Assert-MonitorStopped
    $hadDist = Test-PlainPath $dist $true
    $originalHash = Get-ConfigHash $oldConfig
    $dotnet = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $dotnet) { throw 'Install a .NET SDK supporting .NET 11 to build from source.' }

    Push-Location -LiteralPath $root
    try {
        $sdkVersion = & $dotnet.Source --version
        if ($LASTEXITCODE -ne 0 -or "$sdkVersion" -notmatch '^(\d+)\.' -or [int]$Matches[1] -lt 11) {
            throw "A .NET SDK supporting .NET 11 is required. Selected SDK: $sdkVersion"
        }
        $workingTreeState = 'unknown'
        if ((Test-Path -LiteralPath (Join-Path $root '.git')) -and (Get-Command git -CommandType Application -ErrorAction SilentlyContinue)) {
            try {
                $gitStatus = & git -C $root status --porcelain --untracked-files=normal
                if ($LASTEXITCODE -eq 0) { $workingTreeState = if ($gitStatus) { 'dirty' } else { 'clean' } }
            } catch { Write-Warning "Git status unavailable. Using unknown working-tree state." }
        }

        Assert-DirectoryChain $artifacts
        [void](New-Item -ItemType Directory -Path $work)
        Assert-DirectoryChain $work
        [void](New-Item -ItemType Directory -Path $publish)
        Assert-DirectoryChain $publish
        [void](New-Item -ItemType Directory -Path $staging)
        Assert-DirectoryChain $staging
        foreach ($empty in @($publish, $staging)) {
            if ([IO.Directory]::GetFileSystemEntries($empty).Length -ne 0) { throw "Expected empty directory: $empty" }
        }
        & $dotnet.Source publish $project -c Release -r win-x64 --self-contained false -p:WindowsAppSDKSelfContained=false -p:Platform=x64 "-p:BuildWorkingTreeState=$workingTreeState" "-p:DistributionAppHostPath=$stagedExe" -o $publish
        if ($LASTEXITCODE -ne 0) { throw "Publish failed (exit $LASTEXITCODE)." }
    } finally { Pop-Location }

    Assert-DirectoryChain $publish
    Assert-PlainTree $publish
    Assert-DirectoryChain $staging
    Assert-PlainTree $staging
    $app = Join-Path $staging 'app'
    [void](New-Item -ItemType Directory -Path $app)
    foreach ($entry in ([IO.DirectoryInfo]::new($publish)).EnumerateFileSystemInfos()) {
        if ($entry.Name -eq 'RS2Monitor.exe') { continue } # The SDK created the relative host in staging.
        $destination = if ($entry.Name -in @('RS2Monitor.pri', 'data', 'mod')) { $staging } else { $app }
        Copy-Item -LiteralPath $entry.FullName -Destination $destination -Recurse -Force
    }
    Assert-Distribution $staging
    if (Test-PlainPath $newConfig $false) { throw "Unexpected config.json in fresh staging: $newConfig" }
    Invoke-StagedSelfTest $staging (Join-Path $work 'self-test-temp') ([ref]$keepSelfTestMarker)

    Assert-DirectoryChain $app
    if ((Test-PlainPath $dist $true) -ne $hadDist -or (Get-ConfigHash $oldConfig) -ne $originalHash) {
        throw 'The previous distribution or config.json changed during the build.'
    }
    $configSource = $oldConfig
    $expectedHash = $originalHash
    if ($null -eq $originalHash) {
        $configSource = Join-Path $app 'config.example.json'
        $expectedHash = Get-ConfigHash $configSource
    }
    [IO.File]::Copy($configSource, $newConfig, $false)
    if ((Get-ConfigHash $newConfig) -ne $expectedHash) { throw 'Staged config.json hash mismatch.' }

    # All move endpoints are fixed children of the repository or this unique work directory.
    Assert-DirectoryChain $staging
    Assert-Distribution $staging
    if (Test-PlainPath $backup $true) { throw "Backup destination already exists: $backup" }
    if ((Test-PlainPath $dist $true) -ne $hadDist) { throw "Distribution changed: $dist" }
    if ($hadDist) { Assert-PlainTree $dist }
    if ((Get-ConfigHash $oldConfig) -ne $originalHash) { throw 'config.json changed before the switch.' }
    if ((Get-ConfigHash $newConfig) -ne $expectedHash) { throw 'Staged config.json changed before the switch.' }
    Assert-MonitorStopped

    $switchStarted = $true
    if ($hadDist) {
        [IO.Directory]::Move($dist, $backup)
        Assert-DirectoryChain $backup
        if ((Get-ConfigHash (Join-Path $backup 'config.json')) -ne $originalHash) {
            throw 'config.json changed while moving the previous distribution.'
        }
        Assert-DirectoryChain $staging
        Assert-MonitorStopped
    }
    [IO.Directory]::Move($staging, $dist)
    Assert-DirectoryChain $dist
    Assert-Distribution $dist
    if ((Get-ConfigHash $oldConfig) -ne $expectedHash) { throw 'Final config.json hash mismatch.' }
    if ($hadDist -and (Get-ConfigHash (Join-Path $backup 'config.json')) -ne $originalHash) {
        throw 'The backed-up config.json changed during the switch.'
    }
    $verified = $true
} catch {
    if ($null -ne $markerStream) {
        $reason = if ($switchStarted) { 'Switch started. Manual recovery required.' }
        elseif ($keepSelfTestMarker) { 'Stopped before the switch. SelfTest exit unconfirmed. Marker retained.' }
        else { 'Stopped before the distribution switch.' }
        throw "$reason $($_.Exception.Message) | marker: $marker | $paths"
    }
    throw
} finally {
    try {
        if ($null -ne $markerStream) {
            $markerStream.Dispose()
            if (-not $keepSelfTestMarker -and (-not $switchStarted -or $verified)) {
                Assert-DirectoryChain $artifacts
                [IO.File]::Delete($marker)
            }
        }
    } catch {
        throw "Build marker cleanup failed: $($_.Exception.Message) | inspect $marker | $paths"
    } finally {
        $gate.ReleaseMutex()
        $gate.Dispose()
    }
}
if ($hadDist) { Write-Host "Previous distribution: $backup" }
Write-Host "Ready: $dist"
