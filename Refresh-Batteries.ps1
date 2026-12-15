param(
    [string]$OutputPath = (Join-Path $env:LOCALAPPDATA 'MontereyBatteryEngine\batteries.json'),
    [switch]$DeviceChanged,
    [switch]$Hybrid,
    [switch]$Balanced,
    [switch]$Logitech,
    [switch]$UsbHeadsets,
    [switch]$Gamepads,
    [switch]$VendorHeadsets,
    [switch]$AppleAap
)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'publish-r2r\BatteryEngine.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'Run BuildReadyToRun.ps1 first.' }
if ($Hybrid -and $Balanced) { throw 'Choose one mode.' }
$mode = if ($Balanced) { '--balanced' } else { '--hybrid' }
$flags = @($mode, '--connected-only', '--cache-seconds', '15')
if ($Logitech) { $flags += '--logitech' }
if ($UsbHeadsets) { $flags += '--usb-headsets' }
if ($Gamepads) { $flags += '--gamepads' }
if ($VendorHeadsets) { $flags += '--vendor-headsets' }
if ($AppleAap) { $flags += '--apple-aap' }
if ($DeviceChanged) { $flags += '--refresh' }
$raw = & $exe @flags
if ($LASTEXITCODE -ne 0) { throw "BatteryEngine exit code $LASTEXITCODE; previous snapshot preserved." }
$json = $raw -join "`n"
$parsed = ConvertFrom-Json -InputObject $json
if ($parsed.schemaVersion -ne 2) { throw 'Unexpected snapshot schema; previous snapshot preserved.' }
$dest = [System.IO.Path]::GetFullPath($OutputPath)
[void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($dest))
$temp = $dest + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
try {
    [System.IO.File]::WriteAllText($temp, $json, (New-Object System.Text.UTF8Encoding($false)))
    if ([System.IO.File]::Exists($dest)) { [System.IO.File]::Replace($temp, $dest, [System.Management.Automation.Language.NullString]::Value) }
    else { [System.IO.File]::Move($temp, $dest) }
} finally { if ([System.IO.File]::Exists($temp)) { [System.IO.File]::Delete($temp) } }
Write-Output $dest
