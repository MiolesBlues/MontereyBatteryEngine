param([ValidateSet('win-x64','win-arm64')][string]$Runtime = 'win-x64', [switch]$SelfContained)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$project = Join-Path $PSScriptRoot 'BatteryEngine.csproj'
Push-Location $PSScriptRoot
try {
    $sdk = & dotnet --version
    if ($LASTEXITCODE -ne 0) { throw 'Install a supported .NET 10 SDK (see global.json)'  }
    $major = [int](($sdk -split '\.')[0])
    if ($major -ne 10) { throw 'Install a supported .NET 10 SDK (see global.json)'  }
    $tfm = 'net10.0-windows10.0.19041.0'
    $folder = if ($SelfContained) { "publish-self-contained-$Runtime" } else { 'publish-r2r' }
    $out = Join-Path $PSScriptRoot $folder
    $selfContainedValue = $SelfContained.IsPresent.ToString().ToLowerInvariant()
    $props = @("-p:BatteryEngineTargetFramework=$tfm", "-p:RuntimeIdentifier=$Runtime", "-p:SelfContained=$selfContainedValue", '-p:PublishReadyToRun=true', '-p:PublishTrimmed=false', '-p:PublishReadyToRunShowWarnings=true')
    Write-Host "SDK: $sdk; target: $tfm; runtime: $Runtime; ReadyToRun; self-contained: $selfContainedValue"
    & dotnet restore $project @props --force
    if ($LASTEXITCODE -ne 0) { throw 'ReadyToRun restore failed' }
    & dotnet publish $project -c Release @props --no-restore -o $out
    if ($LASTEXITCODE -ne 0) { throw 'ReadyToRun publish failed' }
    & (Join-Path $out 'BatteryEngine.exe') --self-test
    if ($LASTEXITCODE -ne 0) { throw 'ReadyToRun fixtures failed' }
    Write-Host "Built: $out\BatteryEngine.exe"
} finally {
    Pop-Location
}
