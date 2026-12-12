# Run with pwsh. This fixture exercises the layout checker without launching a binary.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\Build.ps1') -LoadHelpers

function Assert-Rejected([string]$Directory, [string]$ExpectedMessage) {
    try { Assert-Distribution $Directory }
    catch {
        if ($_.Exception.Message.StartsWith($ExpectedMessage, [StringComparison]::Ordinal)) { return }
        throw
    }
    throw "Expected validation to fail: $ExpectedMessage"
}

$fixture = [IO.Directory]::CreateTempSubdirectory('RS2Monitor-layout-')
$dist = Join-Path $fixture.FullName '配布 test'
try {
    $app = [IO.Directory]::CreateDirectory((Join-Path $dist 'app')).FullName
    $data = [IO.Directory]::CreateDirectory((Join-Path $dist 'data')).FullName
    $probe = 'mod\RS2ConsoleProbe\scripts'
    $sourceProbe = Join-Path $PSScriptRoot "..\..\$probe"
    $probeDir = [IO.Directory]::CreateDirectory((Join-Path $dist $probe)).FullName
    foreach ($file in ([IO.DirectoryInfo]::new($sourceProbe)).EnumerateFiles()) {
        [IO.File]::Copy($file.FullName, (Join-Path $probeDir $file.Name))
    }
    foreach ($name in @('RS2Monitor.exe', 'RS2Monitor.pri', 'config.json')) {
        [IO.File]::WriteAllText((Join-Path $dist $name), '{}')
    }
    [IO.File]::WriteAllText((Join-Path $data 'quest-event-index.json'), '{}')
    foreach ($name in @(
        'RS2Monitor.dll', 'config.example.json', 'WinRT.Runtime.dll', 'Microsoft.Windows.SDK.NET.dll',
        'Microsoft.WinUI.dll', 'Microsoft.WindowsAppRuntime.Bootstrap.dll',
        'Microsoft.WindowsAppRuntime.Bootstrap.Net.dll', 'Microsoft.Web.WebView2.Core.dll',
        'Fixture.Managed.dll', 'Fixture.Native.dll'
    )) {
        [IO.File]::WriteAllText((Join-Path $app $name), 'fixture')
    }
    [IO.File]::WriteAllText((Join-Path $app 'RS2Monitor.runtimeconfig.json'), @'
{"runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":"11.0.0"}}}
'@)
    [IO.File]::WriteAllText((Join-Path $app 'RS2Monitor.deps.json'), @'
{
  "runtimeTarget": {"name": ".NETCoreApp,Version=v11.0/win-x64"},
  "targets": {".NETCoreApp,Version=v11.0/win-x64": {"Fixture/1.0": {
    "runtime": {"lib/net11.0/Fixture.Managed.dll": {}},
    "native": {"runtimes/win-x64/native/Fixture.Native.dll": {}}
  }}}
}
'@)
    Assert-Distribution $dist
    $flat = [IO.Directory]::CreateDirectory((Join-Path $fixture.FullName 'flat')).FullName
    foreach ($source in @($dist, $app, $data)) {
        foreach ($file in ([IO.DirectoryInfo]::new($source)).EnumerateFiles()) {
            [IO.File]::Copy($file.FullName, (Join-Path $flat $file.Name))
        }
    }
    Assert-Rejected $flat 'Missing runtime configuration'

    foreach ($relative in @('RS2Monitor.pri', 'app\Fixture.Managed.dll', 'app\Fixture.Native.dll', 'data\quest-event-index.json', "$probe\main.lua")) {
        $path = Join-Path $dist $relative
        [IO.File]::Move($path, "$path.saved")
        Assert-Rejected $dist 'Missing or empty distribution asset'
        [IO.File]::Move("$path.saved", $path)
    }
    foreach ($relative in @('app\RS2Monitor.pri', 'app\RS2Monitor.exe', 'app\config.json', 'quest-event-index.json',
        'config.example.json', 'data\Fixture.Managed.dll', 'RS2Monitor.dll', 'app\main.lua')) {
        $path = Join-Path $dist $relative
        [IO.File]::WriteAllText($path, 'duplicate')
        Assert-Rejected $dist 'Misplaced distribution asset'
        [IO.File]::Delete($path)
    }
    $nested = [IO.Directory]::CreateDirectory((Join-Path $app 'nested')).FullName
    $entry = Join-Path $probeDir 'main.lua'
    [IO.File]::AppendAllText($entry, 'changed')
    Assert-Rejected $dist 'Console Probe content mismatch'
    [IO.File]::Copy((Join-Path $sourceProbe 'main.lua'), $entry, $true)
    $extra = Join-Path $probeDir 'extra.lua'
    [IO.File]::WriteAllText($extra, 'unknown')
    Assert-Rejected $dist 'Unexpected Console Probe asset'
    [IO.File]::Delete($extra)
    [IO.File]::WriteAllText((Join-Path $nested 'hostpolicy.dll'), 'forbidden')
    Assert-Rejected $dist 'Unexpected bundled runtime or excluded asset'
} finally {
    if ($fixture.Parent.FullName -ne [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -or
        -not $fixture.Name.StartsWith('RS2Monitor-layout-', [StringComparison]::Ordinal)) {
        throw "Unexpected fixture cleanup path: $($fixture.FullName)"
    }
    Assert-PlainTree $fixture.FullName
    $fixture.Delete($true)
}
