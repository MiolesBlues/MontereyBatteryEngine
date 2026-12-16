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
    $frameworkProperty = "-p:BatteryEngineTargetFramework=$tfm"
    $out = Join-Path $PSScriptRoot 'publish'
    Write-Host "SDK: $sdk; target: $tfm"
    # Restore and publish evaluate the same project-defined target framework.
    & dotnet restore $project $frameworkProperty '-p:SelfContained=false' --force
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed' }
    & dotnet publish $project -c Release $frameworkProperty --self-contained false --no-restore -o $out
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    & (Join-Path $out 'BatteryEngine.exe') --self-test
    if ($LASTEXITCODE -ne 0) { throw 'Parser tests failed' }
    Write-Host "Built: $out\BatteryEngine.exe"
} finally {
    Pop-Location
}
