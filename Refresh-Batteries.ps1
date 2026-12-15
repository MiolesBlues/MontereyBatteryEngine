param(
    [string]$OutputPath = (Join-Path $env:LOCALAPPDATA 'MontereyBatteryEngine\batteries.json'),
    [switch]$DeviceChanged,
    [switch]$Live,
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
$flags = @($mode, '--connected-only')
if (-not $Live -and -not $DeviceChanged) { $flags += @('--cache-seconds', '15') }
if ($Logitech) { $flags += '--logitech' }
if ($UsbHeadsets) { $flags += '--usb-headsets' }
if ($Gamepads) { $flags += '--gamepads' }
if ($VendorHeadsets) { $flags += '--vendor-headsets' }
if ($AppleAap) { $flags += '--apple-aap' }
if ($DeviceChanged) { $flags += '--refresh' }
# Serialize acquisition and publication for this output path. The engine's own
# scan.lock remains independent; cached manual runs can still return old snapshots.
$dest = [System.IO.Path]::GetFullPath($OutputPath)
[void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($dest))
$lock = $null
$timer = [System.Diagnostics.Stopwatch]::StartNew()
while ($null -eq $lock) {
    try { $lock = [System.IO.File]::Open($dest + '.lock', 'OpenOrCreate', 'ReadWrite', 'None') }
    catch [System.IO.IOException] {
        if ($timer.Elapsed.TotalSeconds -ge 60) { throw 'Snapshot writer lock timed out; previous snapshot preserved.' }
        Start-Sleep -Milliseconds 200
    }
}
$temp = $dest + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
try {
    $raw = & $exe @flags
    if ($LASTEXITCODE -ne 0) { throw "BatteryEngine exit code $LASTEXITCODE; previous snapshot preserved." }
    $json = $raw -join "`n"
    $parsed = ConvertFrom-Json -InputObject $json
    if ($parsed.schemaVersion -ne 2 -or $null -eq $parsed.devices -or -not $parsed.observedAt) {
        throw 'Unexpected snapshot schema; previous snapshot preserved.'
    }
    [System.IO.File]::WriteAllText($temp, $json, (New-Object System.Text.UTF8Encoding($false)))
    if ([System.IO.File]::Exists($dest)) { [System.IO.File]::Replace($temp, $dest, [System.Management.Automation.Language.NullString]::Value) }
    else { [System.IO.File]::Move($temp, $dest) }
} finally {
    try { if ([System.IO.File]::Exists($temp)) { [System.IO.File]::Delete($temp) } }
    finally { $lock.Dispose() }
}
Write-Output $dest
