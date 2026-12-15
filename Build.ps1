$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$project = Join-Path $PSScriptRoot 'BatteryEngine.csproj'
$sdk = & dotnet --version
if ($LASTEXITCODE -ne 0) { throw 'Install .NET SDK 8 or newer' }
$major = [int](($sdk -split '\.')[0])
if ($major -lt 8) { throw 'Install .NET SDK 8 or newer' }
# Use the installed SDK major, as in the validated AirPods scanner.
$tfm = "net$major.0-windows10.0.19041.0"
# Override the project target at restore/build time.
$out = Join-Path $PSScriptRoot 'publish'
& dotnet publish $project -c Release "-p:TargetFramework=$tfm" --self-contained false -o $out
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
& (Join-Path $out 'BatteryEngine.exe') --self-test
if ($LASTEXITCODE -ne 0) { throw 'Parser tests failed' }
Write-Host "Built: $out\BatteryEngine.exe"
