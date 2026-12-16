# v0.2.9 — release automation

No new device protocols or hardware coverage claims. v0.2.8 self-contained publication and fixtures passed; v0.2.9 release packaging and CI are pending execution. See [release notes](docs/RELEASE-NOTES.md).

# v0.2.8 — platform migration

No new device protocols. Managed .NET 10 validation confirmed system power, GATT/PnP and Apple BLE readings; DualSense live reading and Apple AAP transport remain unverified in that test. See [release notes](docs/RELEASE-NOTES.md).

# Monterey Battery Engine v0.2.7 — compatibility inventory

No new hardware protocols; v0.2.7 adds native event bridge source and direct snapshot publication. The 13 existing providers are unchanged.

# Monterey Battery Engine v0.2.6 — compatibility inventory

No new hardware protocols in v0.2.6. AAP fallback confirmed on Windows v0.2.5; live AAP still unverified.

Status: hardware-confirmed means observed on the user's Windows machine, not independently certified for every firmware. Experimental means a parser/provider or explicit candidate is present; it is not a hardware guarantee. Generic protocols have no finite model list. All listed vendor-specific candidates require matching identifiers/service, available data and access.

## Hardware-confirmed in v0.2.3.3 and earlier

- Windows laptop (user's ASUS TUF A15): System Power, 1%.
- User's iPhone: GATT BAS, 1% with PnP fallback; exact phone model not needed by provider.
- AirPods Max 2 (202D): Apple BLE, approximate 10% and unverified user-model binding.
- DualSense (054C:0CE6): Sony HID Bluetooth, approximate 10%, after opt-in enhanced mode. Passive reading confirmed during same connection. No claim for USB, reconnect or other Sony controllers.
- iPad: discovery confirmed earlier, not a fully hardware-validated battery provider for all iPads.

## Apple BLE allowlist (27 IDs)

| Model ID | Product label | Cell layout |
|---|---|---|
| 2002 | AirPods 1 | L/R/case |
| 2003 | Powerbeats 3 | main |
| 2005 | BeatsX | main |
| 2006 | Beats Solo 3 | main |
| 2007 | Beats Studio 3 (alternate reported ID) | main |
| 2009 | Beats Studio 3 | main |
| 200A | AirPods Max Lightning | main |
| 200B | Powerbeats Pro | L/R/case |
| 200C | Beats Solo Pro | main |
| 200D | Powerbeats 4 | main |
| 200E | AirPods Pro 1 | L/R/case |
| 200F | AirPods 2 | L/R/case |
| 2010 | Beats Flex | main |
| 2011 | Beats Studio Buds | L/R/case |
| 2012 | Beats Fit Pro | L/R/case |
| 2013 | AirPods 3 | L/R/case |
| 2014 | AirPods Pro 2 Lightning | L/R/case |
| 2016 | Beats Studio Buds+ | L/R/case |
| 2017 | Beats Studio Pro | main |
| 2019 | AirPods 4 (working mapping) | L/R/case |
| 201B | AirPods 4 ANC | L/R/case |
| 201F | AirPods Max USB-C | main |
| 2024 | AirPods Pro 2 USB-C | L/R/case |
| 2025 | Beats Solo 4 | main |
| 2026 | Beats Solo Buds | L/R |
| 2027 | AirPods Pro 3 (working mapping) | L/R/case |
| 202D | AirPods Max 2 | main |

Names are public ID mappings, not claims of firmware compatibility. All except 202D are experimental in this engine. Actual packet shape and attribution are required. No AirPods 5/Powerbeats Pro 2 dedicated implementation.

## USB headset allowlist (18 VID/PID pairs, experimental; --usb-headsets)

| Device family | VID | PID(s) |
|---|---|---|
| Corsair VOID PRO Wireless | 1B1C | 1B2A |
| SteelSeries Arctis 7 / 2019 | 1038 | 1260, 12AD |
| SteelSeries Arctis Nova 7 family (coarse) | 1038 | 2202, 2206, 220A, 223A, 227A, 22A4 |
| SteelSeries Arctis Nova 7 family (percentage) | 1038 | 22A1, 227E, 2258, 229E, 22AD, 22A9, 22A5, 22A7 |
| HyperX Cloud Alpha Wireless | 03F0 | 098D |

These IDs still require the appropriate HID report collection. No dedicated Razer provider.

## Logitech HID++ (--logitech, experimental)

USB receiver VID 046D, PIDs C52B/C532 (Unifying), C548 (Bolt), HID++ 2.0 features 1004 or 1000. Possible compatible products include MX Master 2S/3/3S, MX Anywhere, MX Keys/Keys Mini, MX Mechanical, Lift, Signature M650, compatible mice/keyboards/trackballs. This is a receiver/protocol allowlist, not a tested per-product list. No Lightspeed, Nano, direct BT HID++ or HID++ 1.0 dedicated implementation.

## Gamepads (--gamepads, experimental except confirmed DualSense BT)

- Sony VID 054C: DualSense 0CE6, DualSense Edge 0DF2, DualShock 4 05C4 and 09CC (USB/full Bluetooth reports).
- Windows Gaming Input: controller that exposes a battery report (Xbox One/Series/Elite and other supported controllers, conditional).
- XInput: wireless Xbox 360/One/Series/Elite or compatible wireless XInput controllers, when API provides battery level; coarse 4-level output only, not percentage. --xinput forces enumeration, slot identity may duplicate other APIs.
- --sony-enhanced changes DualSense Bluetooth reporting mode until reconnect; opt-in only. Possible DirectInput compatibility impact. Do not enable by default.

## New RFCOMM candidates (--vendor-headsets)

- Samsung Galaxy Buds (2019): legacy service and FE/EE frames; L/R only.
- Galaxy Buds+, Buds Live, Buds Pro: model-specific standard SPP, FD/DD frames.
- Galaxy Buds2, Buds2 Pro, Buds FE, Buds3, Buds3 Pro, Buds3 FE, Buds Core: vendor UUID, FD/DD status candidates. All Samsung models are receive-only (no manager handshake), so some may not send status without a session handshake. No physical Windows test. Buds2 public frame fixture verified by independent CRC calculation. Case zero omitted conservatively; charging unknown. Newer models may have different frame layouts; no claim that every candidate works.
- Sony WH-1000XM2/XM3/XM4, WH-XB900N: MDR v1 service, single battery.
- Sony WH-1000XM5/XM6, WH-XB910N: MDR v2 service, single battery.
- Sony WF-1000XM5: MDR v2 service, left/right and case query. All Sony headset models are experimental; version must be confirmed by protocol-info response length before battery query; never cross-fallback opcodes. Only exact known model names (optional brand prefix) and matching service IDs; renamed models may not be recognized.

## Generic providers (not a finite list)

System Power (Windows computers with battery); Windows PnP (paired Bluetooth devices exposing Windows battery property); Bluetooth GATT BAS (180F/2A19); Google Fast Pair BLE advertisements (matching paired address, version-zero and matching battery field); Windows Gaming Input (supported controllers). These can work with otherwise unlisted models including Apple, Samsung, Sony, Bose, JBL, Pixel Buds, Sennheiser, Jabra, Soundcore, Razer, Logitech, Microsoft, Keychron, Android phones and tablets, when they expose the supported data. Not a brand-wide promise. Fast Pair rotating addresses and proprietary protocols may be unavailable.

## Sources for model and protocol interpretation

- Apple Bluetooth ID reference: https://theapplewiki.com/wiki/Bluetooth_PIDs and https://docs.btframework.com/bluetooth/vcl/wclBluetooth.TwclBluetoothLeAppleProximityPairingFrameData.DeviceModel.htm
- Samsung protocol: https://github.com/timschneeb/GalaxyBudsClient/blob/master/GalaxyBudsRFCommProtocol.md and https://github.com/timschneeb/GalaxyBudsClient/blob/master/Galaxy%20Buds%20Plus%20RFComm%20Protocol%20Notes.md
- Samsung service mapping: https://deepwiki.com/timschneeb/GalaxyBudsClient/4-device-specifications-system
- Sony framing, handshake and Samsung public Buds2 sample: https://github.com/ncr/omarchy-headphones/blob/main/PROTOCOL.md
- Sony battery v1/v2: https://srivtx.github.io/channel-fifteen/chapters/09-the-other-brands/ and https://github.com/DaanHessen/sonyctl/blob/master/docs/protocol.md
- Sony V2 field layout: https://git.obamium.net/Obamium/SonyHeadphonesClient/src/commit/015d826cc12c10b07ab8c7cbf5701186fc5fb975/src/ProtocolV2T1.h

This inventory retains the v0.2.4.1 source allowlists. Windows build/hardware checks for v0.2.5 are pending.

## Apple AAP (--apple-aap, experimental)

Optional existing MagicAAP interface, uniquely matched by Windows ContainerId. The AAP battery notification decoder handles main/left/right/case, 1% resolution. No driver is supplied and no model has yet been confirmed on this provider. AirPods/Beats compatibility depends on firmware, existing driver, profile availability and packet layout. On stock Windows retain BLE; do not change security settings.
