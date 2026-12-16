param([string]$Tag)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
[xml]$project = Get-Content -LiteralPath (Join-Path $root 'BatteryEngine.csproj') -Raw
$version = [string]$project.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a three-part project version' }
if (-not $Tag) { $Tag = "v$version" }
if ($Tag -cne "v$version") { throw "Tag $Tag does not match project version v$version" }

# Fresh outputs are required: package only known build directories, not the checkout.
$fd = Join-Path $root 'publish-r2r'
$sc = Join-Path $root 'publish-self-contained-win-x64'
$native = Join-Path $root 'native-build\Release\MontereyBatteryEventBridge.lib'
foreach ($folder in @($fd, $sc)) {
    foreach ($name in @('BatteryEngine.exe','BatteryEngine.dll','BatteryEngine.deps.json','BatteryEngine.runtimeconfig.json','HidSharp.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $folder $name) -PathType Leaf)) { throw "Missing build output: $folder\$name" }
    }
    $unexpected = @(Get-ChildItem -LiteralPath $folder -Recurse -Force -File | Where-Object {
        $_.Name -match '^(batteries\.json|apple-binding\.json|provider-history.*\.json|benchmark.*\.csv|\.env(?:\..*)?)$' -or
        $_.Extension -in @('.log','.lock','.tmp')
    })
    if ($unexpected.Count) { throw "Unexpected local data in $folder; use a clean publish directory" }
    $config = Get-Content -LiteralPath (Join-Path $folder 'BatteryEngine.runtimeconfig.json') -Raw | ConvertFrom-Json
    if ($config.runtimeOptions.tfm -ne 'net10.0') { throw "Unexpected target in $folder" }
    $fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $folder 'BatteryEngine.dll'))
    $builtVersion = '{0}.{1}.{2}' -f $fileVersion.FileMajorPart, $fileVersion.FileMinorPart, $fileVersion.FileBuildPart
    if ($builtVersion -ne $version) { throw "Stale assembly in $folder ($builtVersion); rebuild before packaging" }
}
if ($null -eq $((Get-Content -LiteralPath (Join-Path $fd 'BatteryEngine.runtimeconfig.json') -Raw | ConvertFrom-Json).runtimeOptions.framework)) { throw 'Framework-dependent output has no framework reference' }
foreach ($name in @('coreclr.dll','hostfxr.dll','hostpolicy.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $sc $name) -PathType Leaf)) { throw "Missing self-contained runtime file: $name" }
    if (Test-Path -LiteralPath (Join-Path $fd $name)) { throw "Unexpected runtime file in framework-dependent output: $name" }
}
if (-not (Test-Path -LiteralPath $native -PathType Leaf)) { throw 'Missing native x64 Release library' }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$out = Join-Path $root 'out'
$destination = Join-Path $out 'release-assets'
if (Test-Path -LiteralPath $destination) { throw "Output already exists: $destination. Move or remove that generated directory before packaging again." }
New-Item -ItemType Directory -Path $out -Force | Out-Null
$work = Join-Path $out ('.package-' + [Guid]::NewGuid().ToString('N'))
$assets = Join-Path $work 'assets'
New-Item -ItemType Directory -Path $assets -Force | Out-Null

function Copy-Tree([string]$Source, [string]$Destination) {
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    Get-ChildItem -LiteralPath $Source -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $Destination -Recurse -Force
    }
}
function Add-CommonFiles([string]$Destination) {
    Copy-Item -LiteralPath (Join-Path $root 'COMPATIBILITY.md') -Destination $Destination
    foreach ($name in @('LICENSE','LICENSE.md','LICENSE.txt','NOTICE','NOTICE.txt','THIRD-PARTY-NOTICES.txt')) {
        $file = Join-Path $root $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { Copy-Item -LiteralPath $file -Destination $Destination }
    }
}
function New-Archive([string]$Stage, [string]$Name, [string[]]$Required, [switch]$TestCli) {
    $archive = Join-Path $assets $Name
    [IO.Compression.ZipFile]::CreateFromDirectory($Stage, $archive, [IO.Compression.CompressionLevel]::Optimal, $false)
    $check = Join-Path $work ([Guid]::NewGuid().ToString('N'))
    [IO.Compression.ZipFile]::ExtractToDirectory($archive, $check)
    foreach ($file in $Required) {
        if (-not (Test-Path -LiteralPath (Join-Path $check $file) -PathType Leaf)) { throw "Archive missing $file : $Name" }
    }
    if ($TestCli) {
        & (Join-Path $check 'BatteryEngine.exe') --self-test
        if ($LASTEXITCODE -ne 0) { throw "Extracted CLI fixtures failed: $Name" }
    }
}

try {
    foreach ($variant in @('framework-dependent','self-contained')) {
        $source = if ($variant -eq 'framework-dependent') { $fd } else { $sc }
        $stage = Join-Path $work $variant
        Copy-Tree $source $stage
        Add-CommonFiles $stage
        $requirement = if ($variant -eq 'framework-dependent') { 'Install a supported .NET 10 Runtime for Windows x64.' } else { 'The .NET runtime is bundled; no separate .NET installation is needed.' }
        @"
Monterey Battery Engine $Tag - Windows x64 ($variant)
$requirement
Keep the entire extracted folder together. Open PowerShell in this folder:
  .\BatteryEngine.exe --self-test
  .\BatteryEngine.exe --hybrid --connected-only
Optional providers and documentation:
https://github.com/MiolesBlues/MontereyBatteryEngine
No service, scheduled task or driver is installed by extracting this archive.
"@ | Set-Content -LiteralPath (Join-Path $stage 'START-HERE.txt') -Encoding UTF8
        $required = @('BatteryEngine.exe','BatteryEngine.dll','BatteryEngine.deps.json','BatteryEngine.runtimeconfig.json','HidSharp.dll','START-HERE.txt')
        if ($variant -eq 'self-contained') { $required += @('coreclr.dll','hostfxr.dll','hostpolicy.dll') }
        New-Archive $stage "MontereyBatteryEngine-$Tag-win-x64-$variant.zip" $required -TestCli
    }
    $stage = Join-Path $work 'native'
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    Copy-Item -LiteralPath $native -Destination $stage
    $nativeStage = Join-Path $stage 'native'
    New-Item -ItemType Directory -Path $nativeStage -Force | Out-Null
    foreach ($name in @('BatteryEventBridge.hpp','BatteryEventBridge.cpp','CMakeLists.txt','INTEGRATION.md')) {
        Copy-Item -LiteralPath (Join-Path (Join-Path $root 'native') $name) -Destination $nativeStage
    }
    # Keep the integration document's links to the build/dependency guides usable.
    $docsStage = Join-Path $stage 'docs'
    New-Item -ItemType Directory -Path $docsStage -Force | Out-Null
    foreach ($name in @('INSTALLATION.md','DEPENDENCIES.md','CLI.md','ARCHITECTURE.md','RELEASING.md','RELEASE-NOTES.md')) {
        Copy-Item -LiteralPath (Join-Path (Join-Path $root 'docs') $name) -Destination $docsStage
    }
    Add-CommonFiles $stage
    @"
Monterey Battery Event Bridge $Tag - Windows x64 / MSVC Release
This is a static library for host integration, not an executable or service.
Use native/BatteryEventBridge.hpp, link MontereyBatteryEventBridge.lib, cfgmgr32.lib
and windowsapp.lib with a compatible x64 MSVC toolchain and CRT configuration.
Use a separately extracted CLI package and follow native/INTEGRATION.md.
"@ | Set-Content -LiteralPath (Join-Path $stage 'START-HERE.txt') -Encoding UTF8
    New-Archive $stage "MontereyBatteryEventBridge-$Tag-win-x64.zip" @('MontereyBatteryEventBridge.lib','native\BatteryEventBridge.hpp','native\BatteryEventBridge.cpp','native\INTEGRATION.md','START-HERE.txt')
    $zips = @(Get-ChildItem -LiteralPath $assets -Filter '*.zip' -File | Sort-Object Name)
    if ($zips.Count -ne 3) { throw 'Expected three ZIP archives' }
    $lines = @($zips | ForEach-Object { "{0}  {1}" -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name })
    [IO.File]::WriteAllText((Join-Path $assets 'SHA256SUMS.txt'), (($lines -join "`n") + "`n"), [Text.Encoding]::ASCII)
    Move-Item -LiteralPath $assets -Destination $destination
    Write-Host "Release assets: $destination"
    Get-ChildItem -LiteralPath $destination | Select-Object Name, Length
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
