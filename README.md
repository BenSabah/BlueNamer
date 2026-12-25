<p align="center">
  <img src="Assets/app.png" alt="BlueNamer icon" width="128" />
</p>

<h1 align="center">BlueNamer</h1>

<p align="center">
  A simple Windows app that renames supported Bluetooth devices—like Apple Magic keyboards and compatible Bluetooth accessories—directly on the device itself, automatically graying out ones that don't support it.
</p>

## Features

- **Hardware-level renaming:** Writes the new name directly into the Bluetooth device (not just Windows's local cache).
- **Automatic capability detection:** Scans both Classic and BLE paired devices, enables supported ones, and grays out unsupported devices with a tooltip explaining why.
- **Post-rename verification:** Re-reads the device name right after writing (Apple HID `HidD_GetFeature` or uncached BLE GATT `0x2A00` read) to confirm the hardware accepted the change.
- **Live auto-refresh:** Uses Windows `DeviceWatcher`s to automatically refresh the list when Bluetooth devices connect, disconnect, or update.
- **Filter toggle:** Toggle unsupported devices on or off (preference saved to `%LocalAppData%\BlueNamer\settings.ini`).
- **Tiny single `.exe` (~0.5 MB):** Built on WPF + .NET Framework 4.8 with zero NuGet packages and zero runtime installs required on Windows 10/11.

## Supported Devices

| Protocol | Method | Examples |
|---|---|---|
| **Bluetooth Low Energy (BLE)** | GATT Generic Access (`0x1800`) → writable Device Name (`0x2A00`) | Compatible BLE mice, keyboards, sensors (e.g., Logitech MX Master 3S M) |
| **Apple Bluetooth HID** | Vendor-defined Feature Report (`UsagePage 0xFF02`, `Usage 0x0055`, `ReportID 0x55`) | Apple Magic Keyboard / Mouse / Trackpad using report `0x55` |

> **Note:** Classic Bluetooth has no universal command for changing a remote device's hardware name. Proprietary audio devices (e.g., AirPods, Sony, Bose, JBL, Jabra) require brand-specific protocols and currently appear grayed out.

## Requirements

- Windows 10 (1903+) or Windows 11 (x64)
- **For prebuilt releases:** Download `BlueNamer.exe` (~0.5 MB) from [Releases](../../releases) and run it directly—.NET Framework 4.8 is built into Windows 10/11.
- **For building from source:** Visual Studio / Build Tools with the **.NET Framework 4.8 targeting pack** and Windows 10/11 SDK.

## Build from Source

```powershell
msbuild BlueNamer.csproj /t:restore,build /p:Configuration=Release /p:Platform=x64
```

Output: `bin\x64\Release\net48\BlueNamer.exe`

## Automated Releases

Pushing a version tag matching `v*` (e.g., `v1.0.0`) triggers [`.github/workflows/release.yml`](.github/workflows/release.yml), which builds and attaches `BlueNamer.exe` directly to a new GitHub Release.

## Project Structure

```text
BlueNamer/
├── Assets/                  # App icon (app.ico, app.png)
├── Converters/              # WPF value converters
├── Models/                  # BluetoothDevice, RenameResult
├── Services/                # BluetoothService, AppleHidNameService, SettingsService
├── ViewModels/              # MainViewModel, BluetoothDeviceViewModel, RelayCommand
├── MainWindow.xaml(.cs)     # WPF main window
└── App.xaml(.cs)            # App startup
```
