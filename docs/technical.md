# Building and diagnosing ChargeTray

Use Windows x64 and the .NET 10 SDK. From the repository root, quit any running copy before publishing or checking. The session mutex causes a second instance to exit silently.

```powershell
dotnet publish ChargeTray.csproj -c Release -r win-x64 --self-contained false -p:DebugType=None -o app
dotnet app/ChargeTray.dll --check
```

The check prints two lines plus a DS4 line when detected in Russian and exits. A missing receiver is a valid result. Run `app\ChargeTray.exe` for the tray UI. Add `--pin` to request all three icons at startup.

## Data flow

- Program.cs owns the WinForms message loop, timers, menu and icon rendering. Each device has an independent worker. Polls for the same device cannot overlap. Timing starts at the beginning of each read. Errors impose a 5-second minimum interval, absent receivers and wired mode impose 10 seconds. Longer user intervals take precedence.
- TrayWindow.cs handles shell notifications and Explorer restarts. Three stable GUIDs identify the icons. Keep the executable path stable for Explorer.
- Hid.cs enumerates Windows HID interfaces and exchanges feature reports. Queries do not change device settings.

## Receiver checks

**Mouse** — 25A7:FA07, MI_01. COL07 sends a 17-byte GetPower feature request (report 8). COL05 receives input report 9 with a two-second read timeout. Validate the header and byte sum modulo 256 (0x55). Byte 6 gives tenths of capacity and byte 7 indicates charging. Offsets are zero-based.

**Headset** — 4C4A:4155, MI_00, COL02. Require one receiver, usage page FF22, 64-byte feature reports (AA), product string Graphite 2 Pro Wireless, USB revision 0012 and matching firmware 0309 and layout responses. Validate on open and repeat after errors or receiver changes. Read millivolts at offset 33 (little-endian, 2000–5000) and percentage from a separate reply (0–100). An unknown charging flag remains unknown. Seeing 0D8C:0379 MI_00 suppresses wireless readings.

**DualShock 4** — Sony 054C:05C4 and 054C:09CC, gamepad usage 01:05. Prefer USB report 01 (64 bytes, status offset 30). Bluetooth report 11 uses offset 32 and CRC32 over A1 and bytes 0–73, with possible Windows padding after byte 77. Read calibration feature 05 only on basic Bluetooth input to request extended mode. Cable bit 4 and level 11 indicate full charge. See [Linux hid-playstation](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-playstation.c).

Local check: 054C:05C4 USB reported 50% charging. Firmware unknown. Bluetooth, reconnect and 09CC remain unverified on hardware.

## Per-user state

All keys are under HKEY_CURRENT_USER.

| Key | Values |
| --- | --- |
| `Software\ChargeTray` | IntervalSeconds and Visible (mouse bit 1, headset bit 2, DS4 bit 4) |
| `Software\Microsoft\Windows\CurrentVersion\Run` | ChargeTray holds the quoted executable path when enabled |
| `Control Panel\NotifyIconSettings` | Pinning requests IsPromoted only for the three matching icon GUIDs. This Windows 11 setting is undocumented and Explorer may ignore it. |

## Protocol references

[Areson GetPower](https://github.com/ahizechi/Battery/blob/main/docs/areson.md) · [Graphite version checks](https://github.com/ferloom/Wireless-Device-Battery-Monitor/blob/v3.1/src/drivers/io_graphite.rs) · [Graphite power status](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/pull/4869)
