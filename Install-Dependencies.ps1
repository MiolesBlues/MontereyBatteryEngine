# Windows x64 development prerequisites. No runtime service or driver installation.
[CmdletBinding()]
param(
    [switch]$Native,
    [switch]$Build,
    [switch]$UseExistingSdk
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitProcess -or
    $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
    throw 'Run this script in 64-bit PowerShell on Windows x64.'
}

function Add-ProcessPath([string]$Directory) {
    if ($Directory -and (Test-Path -LiteralPath $Directory -PathType Container)) {
        if (($env:Path -split ';') -notcontains $Directory) {
            $env:Path = "$Directory;$env:Path"
        }
    }
}
function Refresh-ProcessPath {
    foreach ($scope in @('Machine','User')) {
        $value = [Environment]::GetEnvironmentVariable('Path', $scope)
        foreach ($entry in ($value -split ';')) {
            $expanded = [Environment]::ExpandEnvironmentVariables($entry.Trim('"'))
            if ($expanded -and (($env:Path -split ';') -notcontains $expanded)) {
                $env:Path += ";$expanded"
            }
        }
    }
    Add-ProcessPath (Join-Path $env:ProgramFiles 'dotnet')
}
function Install-Package([string]$Id, [string]$Override = '') {
    $winget = Get-Command winget.exe -CommandType Application -ErrorAction SilentlyContinue
    if (-not $winget) { throw 'WinGet is required to install missing tools. Install/update Microsoft App Installer, then retry.' }
    $arguments = @('install','--id',$Id,'--exact','--source','winget','--accept-package-agreements','--accept-source-agreements')
    if ($Override) { $arguments += @('--override',$Override) }
    Write-Host "Installing $Id ..."
    & $winget.Source @arguments
    $code = $LASTEXITCODE
    if ($code -ne 0) { throw "WinGet failed for $Id (exit $code). Resolve the installer result and rerun; a restart may be required." }
    Refresh-ProcessPath
}
function Get-SdkLines {
    $dotnet = Get-Command dotnet.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($dotnet) { & $dotnet.Source --list-sdks }
}
function Find-Vs2022([switch]$WithCompiler) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path -LiteralPath $vswhere -PathType Leaf)) { return }
    $arguments = @('-latest','-products','*','-version','[17.0,18.0)','-property','installationPath')
    if ($WithCompiler) { $arguments += @('-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64') }
    & $vswhere @arguments | Select-Object -First 1
}
function Find-WindowsSdk {
    $root = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10'
    $reg = Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows Kits\Installed Roots' -ErrorAction SilentlyContinue
    if ($reg -and $reg.KitsRoot10) { $root = $reg.KitsRoot10 }
    $include = Join-Path $root 'Include'
    if (-not (Test-Path -LiteralPath $include -PathType Container)) { return }
    Get-ChildItem -LiteralPath $include -Directory | Where-Object {
        $_.Name -match '^10\.0\.\d+\.\d+$' -and [version]$_.Name -ge [version]'10.0.19041.0' -and
        (Test-Path -LiteralPath (Join-Path $_.FullName 'cppwinrt\winrt\Windows.Devices.Enumeration.h')) -and
        (Test-Path -LiteralPath (Join-Path $root "Lib\$($_.Name)\um\x64\cfgmgr32.lib")) -and
        (Test-Path -LiteralPath (Join-Path $root "Lib\$($_.Name)\um\x64\windowsapp.lib"))
    } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1 -ExpandProperty Name
}
function Find-CMake([string]$VsPath) {
    $candidates = @()
    if ($VsPath) { $candidates += (Join-Path $VsPath 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe') }
    $candidates += (Join-Path $env:ProgramFiles 'CMake\bin\cmake.exe')
    $command = Get-Command cmake.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($command) { $candidates += $command.Source }
    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            $output = & $candidate --version
            if ($LASTEXITCODE -eq 0 -and ($output | Select-Object -First 1) -match 'cmake version (\d+\.\d+\.\d+)') {
                if ([version]$Matches[1] -ge [version]'3.21.0') { return $candidate }
            }
        }
    }
}

Push-Location $PSScriptRoot
try {
    Refresh-ProcessPath
    $sdks = @(Get-SdkLines)
    $existing = @($sdks | Where-Object { $_ -match '^(\d+)\.' -and [int]$Matches[1] -ge 8 })
    $lts = @($sdks | Where-Object { $_ -match '^10\.' })
    if ($UseExistingSdk -and $existing.Count -gt 0) {
        Write-Host 'Using existing .NET SDK (8+).'
    } elseif ($lts.Count -eq 0) {
        Install-Package 'Microsoft.DotNet.SDK.10'
    }
    $dotnet = Get-Command dotnet.exe -CommandType Application -ErrorAction SilentlyContinue
    if (-not $dotnet) { throw 'dotnet.exe not found. Open a new PowerShell and retry.' }
    $sdk = & $dotnet.Source --version
    if ($LASTEXITCODE -ne 0 -or $sdk -notmatch '^(\d+)\.') { throw 'No usable .NET SDK selected. Check dotnet --list-sdks and global.json.' }
    $major = [int]$Matches[1]
    if ($major -lt 8 -or (-not $UseExistingSdk -and $major -lt 10)) { throw "Unexpected active SDK $sdk. Check PATH/global.json or explicitly use -UseExistingSdk." }
    if ($major -ne 10) { Write-Warning "Active SDK is $sdk, not .NET 10 LTS. The build scripts follow the active SDK; 8/9 are out of support." }
    Write-Host "Active .NET SDK: $sdk"
    $cmake = $null
    if ($Native) {
        $vs = Find-Vs2022 -WithCompiler
        $windowsSdk = Find-WindowsSdk
        if (-not $vs -or -not $windowsSdk) {
            $installed = Find-Vs2022
            $components = '--add Microsoft.VisualStudio.Workload.VCTools --add Microsoft.VisualStudio.Component.VC.Tools.x86.x64 --add Microsoft.VisualStudio.Component.VC.CMake.Project --add Microsoft.VisualStudio.Component.Windows11SDK.26100 --includeRecommended'
            if ($installed) {
                $setup = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\setup.exe'
                if (-not (Test-Path -LiteralPath $setup -PathType Leaf)) { throw 'Visual Studio Installer not found. Repair the existing VS 2022 installation.' }
                Write-Host "Adding missing C++ components to $installed ..."
                $process = Start-Process -FilePath $setup -ArgumentList "modify --installPath `"$installed`" $components --passive --norestart" -Wait -PassThru
                if ($process.ExitCode -ne 0) { throw "Visual Studio Installer returned $($process.ExitCode). A restart or manual repair may be required; then rerun." }
            } else {
                Install-Package 'Microsoft.VisualStudio.2022.BuildTools' "--passive --wait --norestart $components"
            }
            Refresh-ProcessPath
            $vs = Find-Vs2022 -WithCompiler
            $windowsSdk = Find-WindowsSdk
        }
        if (-not $vs -or -not $windowsSdk) { throw 'VS 2022 MSVC or Windows SDK with C++/WinRT is still missing. Complete Visual Studio Installer and rerun.' }
        Write-Host "VS 2022: $vs"
        Write-Host "Windows SDK: $windowsSdk"
        $cmake = Find-CMake $vs
        if (-not $cmake) {
            Install-Package 'Kitware.CMake'
            $cmake = Find-CMake $vs
        }
        if (-not $cmake) { throw 'CMake 3.21+ not found. Open a new PowerShell and retry.' }
        Add-ProcessPath (Split-Path -Parent $cmake)
        Write-Host "CMake: $cmake"
        & $cmake --version
    }
    if ($Build) {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'BuildReadyToRun.ps1')
        if ($LASTEXITCODE -ne 0) { throw 'Managed build or fixtures failed.' }
        if ($Native) {
            & $cmake -S native -B native-build -G 'Visual Studio 17 2022' -A x64 "-DCMAKE_GENERATOR_INSTANCE=$vs"
            if ($LASTEXITCODE -ne 0) { throw 'Native configure failed. Check native-build cache and SDK installation.' }
            & $cmake --build native-build --config Release
            if ($LASTEXITCODE -ne 0) { throw 'Native build failed.' }
        }
    }
    Write-Host 'Requested prerequisites verified. NuGet packages are restored by the managed build script.'
    if (-not $Build) { Write-Host 'Rerun with -Build to publish and test the CLI (and compile the native bridge with -Native).' }
} finally {
    Pop-Location
}
