param(
    [ValidateRange(1,20)][int]$Runs = 3,
    [ValidateRange(15,300)][int]$TimeoutSeconds = 60,
    [switch]$BuildComparison,
    [switch]$SmartComparison,
    [switch]$HybridComparison,
    [string]$BaselineFolder
)
$ErrorActionPreference = 'Stop'
if (($SmartComparison -or $HybridComparison) -and ($BuildComparison -or $BaselineFolder -or ($SmartComparison -and $HybridComparison))) { throw 'Choose one comparison mode.' }
$exe = Join-Path $PSScriptRoot 'publish\BatteryEngine.exe'
if (-not $SmartComparison -and -not $HybridComparison -and -not $BaselineFolder -and -not (Test-Path -LiteralPath $exe)) { throw 'Run Build.ps1 first.' }
$modes = @(
    @{Name='active-5'; Args='--scan-seconds 5'},
    @{Name='active-3'; Args='--scan-seconds 3'},
    @{Name='active-1'; Args='--scan-seconds 1'},
    @{Name='passive-5'; Args='--scan-seconds 5 --passive-ble'},
    @{Name='no-ble'; Args='--no-ble'},
    @{Name='no-gatt'; Args='--scan-seconds 5 --no-gatt'},
    @{Name='adaptive-5'; Args='--scan-seconds 5 --adaptive'},
    @{Name='passive-1'; Args='--scan-seconds 1 --passive-ble'},
    @{Name='passive-adaptive'; Args='--scan-seconds 5 --adaptive --passive-ble'}
)
if ($BaselineFolder) {
    if ($BuildComparison) { throw 'Choose BaselineFolder or BuildComparison, not both.' }
    $previous = Join-Path (Resolve-Path -LiteralPath $BaselineFolder).Path 'publish-r2r\BatteryEngine.exe'
    $current = Join-Path $PSScriptRoot 'publish-r2r\BatteryEngine.exe'
    if (-not (Test-Path -LiteralPath $previous) -or -not (Test-Path -LiteralPath $current)) { throw 'Build ReadyToRun for both versions first.' }
    $modes = @(
        @{Name='baseline-balanced'; Args='--balanced --scan-seconds 5'; Exe=$previous},
        @{Name='new-balanced'; Args='--balanced --scan-seconds 5'; Exe=$current},
        @{Name='baseline-no-ble'; Args='--no-ble'; Exe=$previous},
        @{Name='new-no-ble'; Args='--no-ble'; Exe=$current}
    )
}
if ($BuildComparison) {
    $r2r = Join-Path $PSScriptRoot 'publish-r2r\BatteryEngine.exe'
    if (-not (Test-Path -LiteralPath $r2r)) { throw 'Run BuildReadyToRun.ps1 first.' }
    $modes = @(
        @{Name='normal-balanced'; Args='--balanced --scan-seconds 5'; Exe=$exe},
        @{Name='r2r-balanced'; Args='--balanced --scan-seconds 5'; Exe=$r2r},
        @{Name='normal-no-ble'; Args='--no-ble'; Exe=$exe},
        @{Name='r2r-no-ble'; Args='--no-ble'; Exe=$r2r}
    )
}
$folder = Join-Path $PSScriptRoot ('benchmark-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $folder | Out-Null
if ($SmartComparison -or $HybridComparison) {
    $r2r = Join-Path $PSScriptRoot 'publish-r2r\BatteryEngine.exe'
    if (-not (Test-Path -LiteralPath $r2r)) { throw 'Run BuildReadyToRun.ps1 first.' }
    $history = Join-Path $folder 'provider-history.json'
    $modes = @(
        @{Name='balanced'; Args='--balanced --scan-seconds 5'; Exe=$r2r},
        @{Name='smart'; Args=('--smart --scan-seconds 5 --history-file "' + $history + '"'); Exe=$r2r}
    )
    if ($HybridComparison) {
        $hybridHistory = Join-Path $folder 'hybrid-history.json'
        $modes += @{Name='hybrid'; Args=('--hybrid --scan-seconds 5 --history-file "' + $hybridHistory + '"'); Exe=$r2r}
    }
}
$rows = @()
for ($run=1; $run -le $Runs; $run++) {
    for ($i=0; $i -lt $modes.Count; $i++) {
        $mode = $modes[($i+$run-1)%$modes.Count]
        Write-Host "Run $run/$Runs : $($mode.Name)"
        $start = New-Object System.Diagnostics.ProcessStartInfo
        $start.FileName = $exe
        if ($mode.ContainsKey('Exe')) { $start.FileName = $mode.Exe }
        $start.Arguments = '--profile --connected-only ' + $mode.Args
        $start.UseShellExecute = $false
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        $start.CreateNoWindow = $true
        $start.StandardOutputEncoding = [System.Text.Encoding]::UTF8
        $start.StandardErrorEncoding = [System.Text.Encoding]::UTF8
        $p = New-Object System.Diagnostics.Process
        $p.StartInfo = $start
        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        $prefix = Join-Path $folder ("{0:D2}-{1}" -f $run,$mode.Name)
        $ok = $false; $exit = $null; $doc = $null; $problem = $null
        try {
            [void]$p.Start()
            $outTask = $p.StandardOutput.ReadToEndAsync()
            $errTask = $p.StandardError.ReadToEndAsync()
            if (-not $p.WaitForExit($TimeoutSeconds*1000)) {
                try { $p.Kill() } catch { if (-not $p.HasExited) { throw } }
                $p.WaitForExit()
                $problem = 'timeout'
            }
            $clock.Stop()
            $exit = $p.ExitCode
            $out = $outTask.GetAwaiter().GetResult()
            $err = $errTask.GetAwaiter().GetResult()
            $out | Set-Content -LiteralPath ($prefix+'.json') -Encoding UTF8
            if ($err) { $err | Set-Content -LiteralPath ($prefix+'.stderr.txt') -Encoding UTF8 }
            if (-not $problem -and $exit -eq 0) {
                $doc = ConvertFrom-Json -InputObject $out
                if ($null -eq $doc.performance) { throw 'Missing profile data' }
                $ok = $true
            } elseif (-not $problem) { $problem = "exit $exit" }
        } catch { $problem = $_.Exception.Message }
        finally { $clock.Stop(); $p.Dispose() }
        $readings = @()
        if ($ok) {
            $readings = @($doc.devices | Where-Object { $null -ne $_.reading } | ForEach-Object {
                $d = $_
                $cells = @($d.reading.cells | ForEach-Object { "$($_.part)=$($_.percent)%" }) -join ';'
                "$($d.id) [$($d.reading.source)] $cells"
            })
        }
        $rows += [PSCustomObject]@{
            Run=$run; Mode=$mode.Name; OK=$ok; Problem=$problem; ExitCode=$exit
            ExternalWallMs=[math]::Round($clock.Elapsed.TotalMilliseconds,2)
            EngineWallMs=$doc.performance.wallMs; CpuMs=$doc.performance.cpuMs
            OutsideEngineMs=$(if ($ok) { [math]::Round($clock.Elapsed.TotalMilliseconds - $doc.performance.wallMs,2) })
            PeakRamMiB=$doc.performance.peakWorkingSetMiB; PrivateMiB=$doc.performance.privateMiB
            BleMs=$doc.performance.phasesMs.ble; ClassicMs=$doc.performance.phasesMs.inventoryClassic
            LeMs=$doc.performance.phasesMs.inventoryLE; PnpMs=$doc.performance.phasesMs.pnp
            GattMs=$doc.performance.phasesMs.gattWait; GattIncomplete=$doc.performance.gattIncomplete
            GattRequested=$doc.performance.gattRequested; ScanMode=$doc.performance.scanMode
            GattSkipped=$doc.performance.providerPolicy.gattSkipped; BleSkipped=$doc.performance.providerPolicy.bleSkipped
            FullDiscovery=$doc.performance.providerPolicy.fullDiscovery; BleReason=$doc.performance.providerPolicy.bleReason
            EarlyBle=$doc.performance.providerPolicy.earlyBle
            ConnectedCount=$(if ($ok) { @($doc.devices | Where-Object { $_.connected -eq $true }).Count })
            MissingConnected=$(if ($ok) { @($doc.devices | Where-Object { $_.connected -eq $true -and $null -eq $_.reading } | ForEach-Object { $_.id }) -join ' | ' })
            Complete=$(if ($ok) { @($doc.devices | Where-Object { $_.connected -eq $true -and $null -eq $_.reading }).Count -eq 0 } else { $false })
            Packets=$doc.performance.packets; Decoded=$doc.performance.decodedPackets
            ReadingCount=$readings.Count; Readings=($readings -join ' | ')
            Diagnostics=($doc.diagnostics -join ' | ')
        }
        Start-Sleep -Milliseconds 500
    }
}
$rows | Export-Csv -LiteralPath (Join-Path $folder 'benchmark.csv') -NoTypeInformation -Encoding UTF8
$rows | Format-Table Run,Mode,OK,ExternalWallMs,CpuMs,PeakRamMiB,ReadingCount,Packets -AutoSize
Write-Host "Results: $folder"
