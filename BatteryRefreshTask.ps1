# Windows PowerShell 5.1; installs only on explicit -Action Install.
[CmdletBinding()]
param(
    [ValidateSet('Status','Preview','Install','Run','Remove')][string]$Action = 'Status',
    [ValidateRange(1,60)][int]$IntervalMinutes = 1,
    [switch]$Logitech,
    [switch]$UsbHeadsets,
    [switch]$Gamepads,
    [switch]$VendorHeadsets,
    [switch]$AppleAap,
    [switch]$NoPnpEvents,
    [switch]$NoResumeEvents
)
$ErrorActionPreference = 'Stop'
$identity = [System.Security.Principal.WindowsIdentity]::GetCurrent()
$sid = $identity.User.Value
$taskName = 'MontereyBatteryRefresh-' + $sid
$service = New-Object -ComObject 'Schedule.Service'
$service.Connect()
$folder = $service.GetFolder('\')
$dest = Join-Path $env:LOCALAPPDATA 'MontereyBatteryEngine\batteries.json'
# Only this user's uniquely named task is managed.
if ($Action -in @('Status','Run','Remove')) {
    $task = $null
    # Enumerate rather than treating every GetTask exception as "not installed".
    foreach ($candidate in $folder.GetTasks(1)) {
        if ($candidate.Name -eq $taskName) { $task = $candidate; break }
    }
    if ($null -eq $task) {
        if ($Action -eq 'Run') { throw 'Refresh task is not installed. Use -Action Install first.' }
        Write-Output 'Refresh task is not installed.'
        return
    }
    if ($Action -eq 'Remove') {
        $task.Stop(0)
        $folder.DeleteTask($taskName,0)
        Write-Output 'Removed scheduled task. Existing battery JSON and configuration preserved.'
        return
    }
    if ($Action -eq 'Run') {
        [void]$task.Run($null)
        Write-Output 'Refresh requested. Check -Action Status for the last result.'
        return
    }
    $snapshot = $null
    if (Test-Path -LiteralPath $dest -PathType Leaf) {
        try { $snapshot = Get-Content -LiteralPath $dest -Raw | ConvertFrom-Json } catch { Write-Warning 'Snapshot cannot be read.' }
    }
    [pscustomobject]@{
        TaskName = $task.Name
        Enabled = $task.Enabled
        State = @{0='Unknown';1='Disabled';2='Queued';3='Ready';4='Running'}[[int]$task.State]
        LastRunTime = $task.LastRunTime
        LastTaskResult = $task.LastTaskResult
        NextRunTime = $task.NextRunTime
        Command = $task.Definition.Actions.Item(1).Path
        Arguments = $task.Definition.Actions.Item(1).Arguments
        SnapshotPath = $dest
        ObservedAt = if ($null -ne $snapshot) { $snapshot.observedAt } else { $null }
    }
    return
}
$script = Join-Path $PSScriptRoot 'Refresh-Batteries.ps1'
$engine = Join-Path $PSScriptRoot 'publish-r2r\BatteryEngine.exe'
if (-not (Test-Path -LiteralPath $script -PathType Leaf)) { throw 'Refresh-Batteries.ps1 missing.' }
if ($Action -eq 'Install' -and -not (Test-Path -LiteralPath $engine -PathType Leaf)) { throw 'Run BuildReadyToRun.ps1 first.' }
$def = $service.NewTask(0)
$def.RegistrationInfo.Description = 'Monterey battery snapshot; event hints and periodic fallback; current user only.'
$def.Principal.UserId = $sid
$def.Principal.LogonType = 3 # InteractiveToken; no password stored
$def.Principal.RunLevel = 0 # LeastPrivilege
$def.Settings.Enabled = $true
$def.Settings.AllowDemandStart = $true
$def.Settings.StartWhenAvailable = $true
$def.Settings.DisallowStartIfOnBatteries = $false
$def.Settings.StopIfGoingOnBatteries = $false
$def.Settings.WakeToRun = $false
$def.Settings.RunOnlyIfIdle = $false
$def.Settings.RunOnlyIfNetworkAvailable = $false
$def.Settings.MultipleInstances = 2 # IgnoreNew; no event backlog
$def.Settings.ExecutionTimeLimit = 'PT2M'
# A repeating time trigger with no duration repeats indefinitely.
$clock = $def.Triggers.Create(1) # TASK_TRIGGER_TIME
$clock.StartBoundary = [DateTime]::Now.AddSeconds(15).ToString('yyyy-MM-ddTHH:mm:ss',[System.Globalization.CultureInfo]::InvariantCulture)
$clock.Repetition.Interval = 'PT' + $IntervalMinutes + 'M'
$clock.Enabled = $true
$logon = $def.Triggers.Create(9)
$logon.UserId = $sid
$logon.Delay = 'PT5S'
$unlock = $def.Triggers.Create(11)
$unlock.UserId = $sid
$unlock.StateChange = 8 # TASK_SESSION_UNLOCK
$unlock.Delay = 'PT3S'
function Add-EventHint([string]$Channel,[string]$XPath,[string]$Id) {
    try { $log = Get-WinEvent -ListLog $Channel -ErrorAction Stop }
    catch { Write-Warning "Event channel unavailable: $Channel; periodic fallback remains active."; return }
    if (-not $log.IsEnabled) { Write-Warning "Event channel disabled: $Channel; not enabling it."; return }
    $query = '<QueryList><Query Id="0" Path="' + $Channel + '"><Select Path="' + $Channel + '">' + [System.Security.SecurityElement]::Escape($XPath) + '</Select></Query></QueryList>'
    $trigger = $def.Triggers.Create(0) # TASK_TRIGGER_EVENT
    $trigger.Id = $Id
    $trigger.Subscription = $query
    $trigger.Delay = 'PT3S'
    $trigger.Enabled = $true
}
# PnP configuration start/delete hints are not a complete connection event stream.
if (-not $NoPnpEvents) {
    Add-EventHint 'Microsoft-Windows-Kernel-PnP/Configuration' '*[System[Provider[@Name="Microsoft-Windows-Kernel-PnP"] and (EventID=410 or EventID=420)]]' 'pnp-hint'
}
if (-not $NoResumeEvents) {
    Add-EventHint 'System' '*[System[Provider[@Name="Microsoft-Windows-Power-Troubleshooter"] and EventID=1]]' 'resume-hint'
}
$exec = $def.Actions.Create(0)
$exec.Path = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$exec.WorkingDirectory = $PSScriptRoot
# Live bypasses snapshot cache, without forcing a full BLE discovery every minute.
# No activation or trace flags are ever supplied by this scheduler.
$arguments = '-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File "' + $script + '" -Live'
if ($Logitech) { $arguments += ' -Logitech' }
if ($UsbHeadsets) { $arguments += ' -UsbHeadsets' }
if ($Gamepads) { $arguments += ' -Gamepads' }
if ($VendorHeadsets) { $arguments += ' -VendorHeadsets' }
if ($AppleAap) { $arguments += ' -AppleAap' }
$exec.Arguments = $arguments
if ($Action -eq 'Preview') { Write-Output $def.XmlText; return }
# Explicit install/update only, no automatic registration at build or application startup.
# TASK_CREATE_OR_UPDATE=6; TASK_LOGON_INTERACTIVE_TOKEN=3.
$registered = $folder.RegisterTaskDefinition($taskName,$def,6,$sid,$null,3,$null)
Write-Output ('Installed: ' + $registered.Name)
Write-Output ('Snapshot: ' + $dest)
Write-Output ('Interval: ' + $IntervalMinutes + ' minute(s); event hints where available.')
Write-Output 'Use -Action Run to request an immediate update or -Action Remove to uninstall.'
