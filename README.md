# ChargeTray

[![Windows build](https://github.com/AntohaZavr/ChargeTray/actions/workflows/build.yml/badge.svg)](https://github.com/AntohaZavr/ChargeTray/actions/workflows/build.yml) · [Русский](README.ru.md)

See the battery percentage of your wireless mouse, Graphite 2 Pro Wireless headset and DualShock 4 directly in the Windows system tray. Each device gets its own icon. Only connected devices appear in the tray and menu. If no device icon is visible, use the ChargeTray icon to open the menu. **The app menus are in Russian.**

## Will it work with my receiver?

In Device Manager, open the receiver's **Properties → Details → Hardware Ids**. Match the VID and PID below. The mouse uses the Areson GetPower protocol.

| Device | USB hardware ID | What you get |
| --- | --- | --- |
| Wireless mouse · 25A7:FA07 | `VID_25A7&PID_FA07` | Battery in 10% steps and charging status |
| Graphite 2 Pro Wireless · 4C4A:4155 | `VID_4C4A&PID_4155` | Percentage, charging status and voltage on USB revision 0012, firmware 0309 |
| Wired headset · 0D8C:0379 | `VID_0D8C&PID_0379` | Cable detection only. Battery readings are unavailable in this mode. |
| DualShock 4 | Sony 054C:05C4 or 054C:09CC | USB or Bluetooth, estimated charge in 10% steps |

The green DS4 icon loses its bolt when the controller reports **Заряжен** (fully charged). USB takes priority. With saved visibility settings, enable **Показывать DS4** manually. Bluetooth may switch to extended input mode.

## Get started

1. Install the [**.NET Desktop Runtime 10** for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if needed.
2. Download **ChargeTray-win-x64.zip** from the [latest release](https://github.com/AntohaZavr/ChargeTray/releases/latest). Extract all files into a permanent folder.
3. Run **ChargeTray.exe**. No administrator access or extra driver is required. If the icons are hidden, drag them out of the tray overflow.

The **blue** stripe marks the mouse and **purple** marks the headset. Red digits mean 20% or less while off charge. A yellow bolt means the device reports charging, even at 100%. A dash means no reading. Hover for details.

## Using the menu

Click any icon with any mouse button.

| Menu item | Action |
| --- | --- |
| Обновить сейчас | Refresh all readings |
| Интервал опроса | Change polling from the default 1 second to 2, 3, 5, 10, 15, 30 or 60 seconds |
| Показывать мышь / Показывать наушники / Показывать DS4 | Show or hide a device. At least one device must remain enabled. |
| Закрепить все значки | Enable all device icons and request pinning on Windows 11 |
| Настройки панели задач… | Open taskbar settings to enable the icons manually if pinning fails |
| Запускать вместе с Windows | Start at sign-in for your account. Off by default. Disable before moving or deleting the folder. |
| Выход | Quit before updating or running diagnostics |

**Missing headset reading?** Connect just one receiver. To keep using wireless telemetry while charging, use an external charger instead of the PC's USB port. Headset readings can lag behind actual changes.

[Build and diagnostic guide](docs/technical.md) · [Report a problem](https://github.com/AntohaZavr/ChargeTray/issues/new)

When reporting a problem, include Windows and ChargeTray versions, VID:PID, firmware if known, and what you expected to see. Omit serial numbers, full device paths and usernames.
