# Development history

This Git history was reconstructed on 2026-12-15 from the saved versioned source ZIPs. There was no original Git history available. Each release has its own commit and annotated tag; commit timestamps and the import identity are reconstruction metadata, not original authorship or development times. The initial prototype is tagged `v0.1` to match its README. The alternate flat archive of v0.2.3.2 is a packaging variant, not another release.

## Release snapshots

| Tag | Changes | Source archive | Files |
| --- | --- | --- | ---: |
| `v0.1` | Initial Windows battery CLI prototype | `MontereyBatteryEngine.zip` | 6 |
| `v0.1.1` | Fix build framework selection and earbud scaling | `MontereyBatteryEngine-v0.1.1.zip` | 6 |
| `v0.1.2` | Deduplicate devices by Windows ContainerId | `MontereyBatteryEngine-v0.1.2.zip` | 7 |
| `v0.1.3` | Persist opt-in Apple device binding | `MontereyBatteryEngine-v0.1.3.zip` | 7 |
| `v0.1.4` | Add profiling, passive BLE and benchmarks | `MontereyBatteryEngine-v0.1.4.zip` | 8 |
| `v0.1.5` | Add adaptive BLE scan and optional cache | `MontereyBatteryEngine-v0.1.5.zip` | 9 |
| `v0.1.6` | Add balanced mode and ReadyToRun builds | `MontereyBatteryEngine-v0.1.6.zip` | 10 |
| `v0.1.7` | Use source-generated JSON and structural equality | `MontereyBatteryEngine-v0.1.7.zip` | 11 |
| `v0.1.8` | Add smart provider selection and history | `MontereyBatteryEngine-v0.1.8.zip` | 13 |
| `v0.1.9` | Add hybrid early BLE discovery | `MontereyBatteryEngine-v0.1.9.zip` | 13 |
| `v0.2.0` | Expand Apple and Beats model coverage | `MontereyBatteryEngine-v0.2.0.zip` | 13 |
| `v0.2.1` | Add Logitech HID++ receiver provider | `MontereyBatteryEngine-v0.2.1.zip` | 14 |
| `v0.2.2` | Add device classes and USB headset provider | `MontereyBatteryEngine-v0.2.2.zip` | 16 |
| `v0.2.3` | Add Sony gamepad HID and XInput | `MontereyBatteryEngine-v0.2.3.zip` | 17 |
| `v0.2.3.1` | Add Sony enhanced mode diagnostics | `MontereyBatteryEngine-v0.2.3.1.zip` | 17 |
| `v0.2.3.2` | Handle Windows HID feature report descriptors | `MontereyBatteryEngine-v0.2.3.2.zip` | 17 |
| `v0.2.3.3` | Fix Sony feature report buffer limit | `MontereyBatteryEngine-v0.2.3.3.zip` | 17 |
| `v0.2.4` | Add experimental Samsung and Sony RFCOMM providers | `MontereyBatteryEngine-v0.2.4.zip` | 19 |
| `v0.2.4.1` | Fix CS0136 local variable collision | `MontereyBatteryEngine-v0.2.4.1.zip` | 19 |
| `v0.2.5` | Add optional Apple AAP transport and fallback | `MontereyBatteryEngine-v0.2.5.zip` | 20 |
| `v0.2.6` | Add scheduled refresh and event hints | `MontereyBatteryEngine-v0.2.6.zip` | 21 |
| `v0.2.7` | Add native C++ event bridge and direct snapshot publishing | `MontereyBatteryEngine-v0.2.7.zip` | 26 |

## Development after the archive import

- v0.2.8: .NET 10 LTS, Windows CI and self-contained publication; Windows self-contained build and fixtures confirmed.
- v0.2.9: release packaging, SHA-256 checksums and tag-triggered draft releases. These are ordinary Git development commits, not reconstructed historical archives. Tags are created by the maintainer after validation.

## Import scope and privacy

Source ZIPs were imported in version order, not regenerated from the latest code. The tags preserve historical code, including known bugs fixed by later releases. The source trees are not byte-identical to the original ZIPs: Bluetooth MACs and device-specific ContainerId test values were replaced with synthetic values, device-name examples were anonymized, and the unused 19-byte tail of captured Apple advertisements was zeroed while retaining the eight bytes used by the decoder. Protocol UUIDs and the public Samsung/AAP fixtures were not altered. Documentation examples use placeholder addresses. No personal diagnostic logs, raw benchmark exports, saved bindings, compiled binaries or local configuration were included. The original source archives are not embedded.

The original v0.2.7 sources compiled on Windows, and the direct snapshot was observed. The sanitized repo has not been built in the import environment. The old Task Scheduler mechanism was tested and removed on the target machine. Native integration with Monterey Core and live event tests remain outstanding. Vendor hardware coverage is not implied by parser fixtures; AAP requires a working compatible transport.

## Publishing and licensing

No project license was supplied. No license has been assigned by the importer. Review third-party source references and applicable licenses before choosing a project license or distributing publicly. The historical README and COMPATIBILITY.md retain protocol references. No GitHub remote is configured.

## Original archive checksums

These SHA-256 values identify the original input archives; the archives themselves are intentionally not included.

- `MontereyBatteryEngine.zip`: `facb1952b25af3b898e5ac4d54d8d60e8b00cee8e0d4e5e26d0f1aa827465e7e`
- `MontereyBatteryEngine-v0.1.1.zip`: `8c4d5e3d8cd6c3bc2e2b95ec477f98a51e8b7f9cb6fb8effb2fbe389d39edb38`
- `MontereyBatteryEngine-v0.1.2.zip`: `afb27b8e9b40c29ac8e20c7322c5281e9fb098fb3711157f5e7a2d3ac5dbd498`
- `MontereyBatteryEngine-v0.1.3.zip`: `b6a01de59a6655896202d36ca69b48b0665079bb9af36da16fdf64e7cabbd72a`
- `MontereyBatteryEngine-v0.1.4.zip`: `6eaf86c4451df8690c7bcc0be2191e62e6b12b616a3120bb2b99900b4b8ef8d1`
- `MontereyBatteryEngine-v0.1.5.zip`: `509533def9fc587f238081fb2e331cc1c82eec31bf79a1058614b1243d08478a`
- `MontereyBatteryEngine-v0.1.6.zip`: `8bf33c365959328c8ec78d6716a1ecbf5be3c7e2e7470549045eb5c5d093c7ee`
- `MontereyBatteryEngine-v0.1.7.zip`: `3d2b41cb9f124868bfed70dcd037c0cc2db34e100f753bf48bb63a4c9c24ed4c`
- `MontereyBatteryEngine-v0.1.8.zip`: `be9fd8affd9d924039ba58a292b9b2821312c2bdb706ecaebf946b2d84fb5ae2`
- `MontereyBatteryEngine-v0.1.9.zip`: `1637b6fdd4c22cab637c9c704e21e030b4f9256a456d7889e34aae0c269cdffe`
- `MontereyBatteryEngine-v0.2.0.zip`: `ca4eb273bb0d9d5605a788aaee68257891ea966def8928f511feccb2e04d2db1`
- `MontereyBatteryEngine-v0.2.1.zip`: `8191d5d1c67fbc7401c76deaf2ca9fb925858f37878d73afb49c0be0cf1e10ce`
- `MontereyBatteryEngine-v0.2.2.zip`: `13041a9c93ed2916acddd017f2e893cfe8d4a1f415d8f950c7edbfcc31baa8b5`
- `MontereyBatteryEngine-v0.2.3.zip`: `0a7f51bd656dd8b411eb30bcdb182d1e69ced13b83012febdd3ae56991b49540`
- `MontereyBatteryEngine-v0.2.3.1.zip`: `3ba36f363f682a269e4eae46b3f6f4507668b9c3ef662b2cb40e75df26b59d58`
- `MontereyBatteryEngine-v0.2.3.2.zip`: `3c58488460ef3f49639611007739a1e654883fe87220088dff4cd8d59e25da79`
- `MontereyBatteryEngine-v0.2.3.3.zip`: `6d54dccaccd96f4969f2e0c211a00ad16d98d705ab1d3a9c1e3953cd87c48635`
- `MontereyBatteryEngine-v0.2.4.zip`: `5c39884e7ab1c7004f8029e69abe31bc48ea8c44f00ecd9081df6866c3378426`
- `MontereyBatteryEngine-v0.2.4.1.zip`: `95dbc86f6bc6aa4016719cb2ed467ec8934226e3b3e5f9fa631f76c714a9c63e`
- `MontereyBatteryEngine-v0.2.5.zip`: `45156eaf28b6ed6dc318d7a6ca0d59a93811455eb762ebd5607642a39d951a0b`
- `MontereyBatteryEngine-v0.2.6.zip`: `4ede6313297e1999c34986bde95398c0c0ac14d65d51ea46a4e36afec9c79c3c`
- `MontereyBatteryEngine-v0.2.7.zip`: `7b8f69e8eb0b8fc7ace6fa42f2e1b41669f683814a66f3ca3ec0c53658733016`
