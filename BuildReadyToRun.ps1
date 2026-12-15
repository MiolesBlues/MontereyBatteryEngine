param([ValidateSet('win-x64','win-arm64')][string]$Runtime = 'win-x64')
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$project = Join-Path $PSScriptRoot 'BatteryEngine.csproj'
$sdk = & dotnet --version
if ($LASTEXITCODE -ne 0) { throw 'Install .NET SDK 8 or newer' }
$major = [int](($sdk -split '\.')[0])
if ($major -lt 8) { throw 'Install .NET SDK 8 or newer' }
$tfm = "net$major.0-windows10.0.19041.0"
$out = Join-Path $PSScriptRoot 'publish-r2r'
$props = @("-p:BatteryEngineTargetFramework=$tfm", "-p:RuntimeIdentifier=$Runtime", '-p:SelfContained=false', '-p:PublishReadyToRun=true', '-p:PublishTrimmed=false', '-p:PublishReadyToRunShowWarnings=true')
Write-Host "SDK: $sdk; target: $tfm; runtime: $Runtime; ReadyToRun"
& dotnet restore $project @props --force
if ($LASTEXITCODE -ne 0) { throw 'ReadyToRun restore failed' }
& dotnet publish $project -c Release @props --no-restore -o $out
if ($LASTEXITCODE -ne 0) { throw 'ReadyToRun publish failed' }
& (Join-Path $out 'BatteryEngine.exe') --self-test
if ($LASTEXITCODE -ne 0) { throw 'ReadyToRun fixtures failed' }
Write-Host "Built: $out\BatteryEngine.exe"
