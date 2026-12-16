# Building and publishing releases

The Windows workflow (`.github/workflows/windows-build.yml`) runs on branch pushes, pull requests, version-tag pushes and manual dispatch. The build job has read-only repository access. Only the release job, triggered by a tag push and gated on successful packaging, receives `contents: write`. It uses the repository's built-in `GITHUB_TOKEN`, not a personal token. No Docker or external release service is required.

## Assets

For a tag such as `v0.2.9`, the following files are produced:

| Asset | Purpose |
| --- | --- |
| `MontereyBatteryEngine-v0.2.9-win-x64-self-contained.zip` | Complete CLI and .NET 10 runtime; recommended for end users |
| `MontereyBatteryEngine-v0.2.9-win-x64-framework-dependent.zip` | Smaller CLI; requires serviced Windows x64 .NET 10 Runtime |
| `MontereyBatteryEventBridge-v0.2.9-win-x64.zip` | MSVC Release static library, header, source and host integration guides |
| `SHA256SUMS.txt` | SHA-256 hashes of the three ZIP files |

Extract the full CLI ZIP, not just the executable. The native ZIP is not a runnable application. Build inputs and release packages are x64; ARM64 is not included. ZIPs are not code signed. A checksum validates file integrity against the downloaded manifest, not publisher identity. Review project and third-party redistribution rights before making the first public release. Runtime notices supplied by the .NET publish are retained; project LICENSE/NOTICE files, if present, are included. This automation does not perform a full third-party license audit.

## Local packaging (Windows x64)

Use a clean checkout and build all three outputs. Do not copy personal logs, device bindings or snapshots into build folders. The packaging script refuses a version mismatch or existing output directory. If reusing a checkout, remove or move the **generated** `publish-r2r`, `publish-self-contained-win-x64`, `native-build` and `out/release-assets` directories before rebuilding. See [dependencies](DEPENDENCIES.md).

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1 -SelfContained
cmake -S native -B native-build -G 'Visual Studio 17 2022' -A x64
if ($LASTEXITCODE -ne 0) { throw 'Native configure failed' }
cmake --build native-build --config Release
if ($LASTEXITCODE -ne 0) { throw 'Native build failed' }
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Package-Release.ps1 -Tag v0.2.9
```

Stop if either managed build fails. The script packages the complete publish directories and native library, checks the tag against the project version, validates output types, extracts each ZIP to a temporary directory, runs `--self-test` from both extracted CLI folders and generates checksums. The completed files are moved to `out/release-assets`. No GitHub operation occurs in this local script. If packaging fails, the staging directory is removed and a completed assets directory is not published.

Verify the downloaded ZIPs (place the manifest and ZIPs in the same folder):

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if ((Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash -ine $hash) {
        throw "Checksum mismatch: $name"
    }
    Write-Host "OK: $name"
}
```

For a single download, compare `Get-FileHash -Algorithm SHA256 -LiteralPath <zip>` to its corresponding manifest line instead. Extract, then execute `BatteryEngine.exe --self-test` and a live scan. The hosted runner has no physical test devices; fixtures and packaging checks do not prove live Bluetooth, USB or host integration.

## Publish a version

1. Update `BatteryEngine.csproj` version, cache key in `Program.cs`, release notes and documentation in a normal commit. Push the branch and check the Windows workflow is green. Inspect the `MontereyBatteryEngine-release-assets` artifact.
2. Confirm hardware smoke tests on Windows and review licensing and third-party notices. Do not publish just because CI passed.
3. Create and push a new annotated tag matching the three-part project version exactly:

```powershell
git tag -a v0.2.9 -m 'Release v0.2.9 - release automation'
git push origin v0.2.9
```

The tag workflow repeats the build, fixtures, packaging and checksum validation. Only then does the release job download the named artifact from the same run, verify the checksums and create a draft release with GitHub-generated notes and all four assets. Ordinary branch pushes and pull requests never create releases. Tag/assembly mismatches fail before packaging. The CI artifacts expire after 14 days; published release assets are separate.

4. Open [Releases](https://github.com/MiolesBlues/MontereyBatteryEngine/releases), review the draft, confirm the asset list and release notes, and publish manually. A failed asset upload may leave an incomplete draft: inspect it first. To retry, delete **only an incomplete unpublished draft** in the UI (leave its Git tag untouched), then rerun the failed release job. The workflow refuses to replace assets or overwrite an existing release. For a published release correction, prefer a new version/tag.

### Optional automatic public publishing

After the project license and third-party redistribution obligations have been reviewed, repository maintainers may set an Actions repository variable `MONTEREY_AUTO_PUBLISH` to exactly `true` under **Settings → Secrets and variables → Actions → Variables**. Then the tag job publishes the draft after successful creation and asset uploads. Leaving the variable unset or any other value keeps draft review mandatory. The workflow does not audit licensing itself. Restrict permission to push version tags to trusted maintainers. If repository settings restrict the built-in token's release permissions or disable Actions, the release job fails; no PAT should be added simply to bypass policy.

References: [GitHub CLI release create](https://cli.github.com/manual/gh_release_create), [release edit](https://cli.github.com/manual/gh_release_edit), [generated release notes](https://docs.github.com/en/repositories/releasing-projects-on-github/automatically-generated-release-notes).
