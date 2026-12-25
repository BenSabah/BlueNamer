using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
using BlueNamer.Models;
using BluetoothDevice = BlueNamer.Models.BluetoothDevice;
using WinRtBluetoothDevice = Windows.Devices.Bluetooth.BluetoothDevice;
using UnicodeEncoding = Windows.Storage.Streams.UnicodeEncoding;

namespace BlueNamer.Services
{
    public class BluetoothService : IBluetoothService
    {
        private const string BleGattCapability = "BLE GATT Device Name (0x2A00)";
        private const int WatcherDebounceMs = 1000;

        private readonly object _watcherLock = new();
        private DeviceWatcher? _classicWatcher;
        private DeviceWatcher? _bleWatcher;
        private Timer? _debounceTimer;
        private bool _classicEnumerationDone;
        private bool _bleEnumerationDone;
        private bool _isWatching;
        private bool _disposed;

        public event EventHandler? DevicesChanged;

        public void StartWatching()
        {
            lock (_watcherLock)
            {
                if (_isWatching || _disposed)
                {
                    return;
                }

                _isWatching = true;
                _classicEnumerationDone = false;
                _bleEnumerationDone = false;
                _debounceTimer = new Timer(_ => DevicesChanged?.Invoke(this, EventArgs.Empty), null, Timeout.Infinite, Timeout.Infinite);

                _classicWatcher = DeviceInformation.CreateWatcher(WinRtBluetoothDevice.GetDeviceSelector());
                _classicWatcher.Added += (_, _) => OnWatcherChange(isClassic: true);
                _classicWatcher.Updated += (_, _) => OnWatcherChange(isClassic: true);
                _classicWatcher.Removed += (_, _) => OnWatcherChange(isClassic: true);
                _classicWatcher.EnumerationCompleted += (_, _) => _classicEnumerationDone = true;
                _classicWatcher.Start();

                _bleWatcher = DeviceInformation.CreateWatcher(BluetoothLEDevice.GetDeviceSelector());
                _bleWatcher.Added += (_, _) => OnWatcherChange(isClassic: false);
                _bleWatcher.Updated += (_, _) => OnWatcherChange(isClassic: false);
                _bleWatcher.Removed += (_, _) => OnWatcherChange(isClassic: false);
                _bleWatcher.EnumerationCompleted += (_, _) => _bleEnumerationDone = true;
                _bleWatcher.Start();
            }
        }

        public void StopWatching()
        {
            lock (_watcherLock)
            {
                _isWatching = false;
                StopWatcher(ref _classicWatcher);
                StopWatcher(ref _bleWatcher);
                _debounceTimer?.Dispose();
                _debounceTimer = null;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            StopWatching();
        }

        private void OnWatcherChange(bool isClassic)
        {
            bool ready = isClassic ? _classicEnumerationDone : _bleEnumerationDone;
            if (!ready)
            {
                return;
            }

            lock (_watcherLock)
            {
                _debounceTimer?.Change(WatcherDebounceMs, Timeout.Infinite);
            }
        }

        private static void StopWatcher(ref DeviceWatcher? watcher)
        {
            if (watcher == null)
            {
                return;
            }

            if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            {
                watcher.Stop();
            }

            watcher = null;
        }

        public async Task<IEnumerable<BluetoothDevice>> GetDevicesAsync()
        {
            var devicesByAddress = new Dictionary<ulong, BluetoothDevice>();
            var unaddressedDevices = new List<BluetoothDevice>();

            await DiscoverClassicDevicesAsync(devicesByAddress, unaddressedDevices);
            await DiscoverBleDevicesAsync(devicesByAddress, unaddressedDevices);

            return devicesByAddress.Values
                .Concat(unaddressedDevices)
                .OrderByDescending(d => d.CanRename)
                .ThenByDescending(d => d.IsConnected)
                .ThenByDescending(d => d.IsPaired)
                .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static async Task DiscoverClassicDevicesAsync(
            Dictionary<ulong, BluetoothDevice> devicesByAddress,
            List<BluetoothDevice> unaddressedDevices)
        {
            string selector = WinRtBluetoothDevice.GetDeviceSelector();
            var deviceInfos = await DeviceInformation.FindAllAsync(selector);

            foreach (var info in deviceInfos)
            {
                var device = new BluetoothDevice
                {
                    Id = info.Id,
                    Name = info.Name,
                    Protocol = BluetoothProtocol.Classic,
                    IsPaired = info.Pairing.IsPaired
                };

                try
                {
                    using var btDevice = await WinRtBluetoothDevice.FromIdAsync(info.Id);
                    if (btDevice != null)
                    {
                        device.Address = btDevice.BluetoothAddress;
                        device.IsConnected = btDevice.ConnectionStatus == BluetoothConnectionStatus.Connected;
                        device.IsPaired = btDevice.DeviceInformation?.Pairing?.IsPaired ?? info.Pairing.IsPaired;
                        if (string.IsNullOrWhiteSpace(device.Name))
                        {
                            device.Name = btDevice.Name;
                        }
                    }
                }
                catch
                {
                    // Fallback: keep basic DeviceInformation metadata when WinRT handle cannot be opened.
                }

                ApplyClassicUnsupportedStatus(device);

                if (device.Address != 0)
                {
                    devicesByAddress[device.Address] = device;
                }
                else
                {
                    unaddressedDevices.Add(device);
                }
            }
        }

        private static async Task DiscoverBleDevicesAsync(
            Dictionary<ulong, BluetoothDevice> devicesByAddress,
            List<BluetoothDevice> unaddressedDevices)
        {
            string selector = BluetoothLEDevice.GetDeviceSelector();
            var deviceInfos = await DeviceInformation.FindAllAsync(selector);

            foreach (var info in deviceInfos)
            {
                var device = new BluetoothDevice
                {
                    Id = info.Id,
                    BleId = info.Id,
                    Name = info.Name,
                    Protocol = BluetoothProtocol.LowEnergy,
                    IsPaired = info.Pairing.IsPaired
                };

                try
                {
                    using var bleDevice = await BluetoothLEDevice.FromIdAsync(info.Id);
                    if (bleDevice != null)
                    {
                        device.Address = bleDevice.BluetoothAddress;
                        device.IsConnected = bleDevice.ConnectionStatus == BluetoothConnectionStatus.Connected;
                        device.IsPaired = bleDevice.DeviceInformation?.Pairing?.IsPaired ?? info.Pairing.IsPaired;
                        if (string.IsNullOrWhiteSpace(device.Name))
                        {
                            device.Name = bleDevice.Name;
                        }

                        if (device.IsPaired)
                        {
                            await ProbeBleRemoteRenameAsync(bleDevice, device);
                        }
                        else
                        {
                            device.CanRename = false;
                            device.DisableReason = "Device must be paired before probing or writing its GATT name.";
                        }
                    }
                    else
                    {
                        device.CanRename = false;
                        device.DisableReason = "Unable to open BLE device handle.";
                    }
                }
                catch (Exception ex)
                {
                    device.CanRename = false;
                    device.DisableReason = $"Failed to query BLE GATT capabilities: {ex.Message}";
                }

                if (device.Address != 0 && devicesByAddress.TryGetValue(device.Address, out var existing))
                {
                    // Dual-mode device: merge metadata and prefer BLE GATT remote rename capability.
                    existing.Protocol = BluetoothProtocol.DualMode;
                    existing.BleId = device.BleId;
                    existing.IsConnected = existing.IsConnected || device.IsConnected;
                    existing.IsPaired = existing.IsPaired || device.IsPaired;
                    if (string.IsNullOrWhiteSpace(existing.Name))
                    {
                        existing.Name = device.Name;
                    }

                    if (!existing.CanRename)
                    {
                        existing.CanRename = device.CanRename;
                        existing.RenameCapability = device.RenameCapability;
                        existing.DisableReason = device.DisableReason;
                    }
                }
                else if (device.Address != 0)
                {
                    devicesByAddress[device.Address] = device;
                }
                else
                {
                    unaddressedDevices.Add(device);
                }
            }
        }

        private static void ApplyClassicUnsupportedStatus(BluetoothDevice device)
        {
            device.CanRename = false;

            if (!device.IsPaired)
            {
                device.DisableReason = "Device must be paired.";
                return;
            }

            if (device.Address == 0)
            {
                device.DisableReason = "Unable to resolve Bluetooth address for this device.";
                return;
            }

            // Probe for Apple Bluetooth HID Device Name Feature Report (UsagePage 0xFF02, Usage 0x0055, ReportID 0x55).
            var appleHid = AppleHidNameService.ProbeDevice(device.Address);
            if (appleHid != null)
            {
                device.HidPath = appleHid.DevicePath;
                device.HidReportId = appleHid.ReportId;
                device.HidReportLength = appleHid.ReportLength;
                device.CanRename = true;
                device.RenameCapability = $"Apple HID Feature Report (0x{appleHid.ReportId:X2})";
                device.DisableReason = string.Empty;

                if (!string.IsNullOrWhiteSpace(appleHid.CurrentName))
                {
                    device.Name = appleHid.CurrentName!;
                }

                return;
            }

            device.DisableReason =
                "Classic Bluetooth has no standard command to write a name into the device hardware, and no supported vendor-specific HID name report was found.";
        }

        private static async Task ProbeBleRemoteRenameAsync(BluetoothLEDevice bleDevice, BluetoothDevice device)
        {
            var serviceResult = await bleDevice.GetGattServicesForUuidAsync(
                GattServiceUuids.GenericAccess,
                BluetoothCacheMode.Cached);

            if (serviceResult.Status != GattCommunicationStatus.Success)
            {
                device.CanRename = false;
                device.DisableReason = FormatGattFailure("Cannot query Generic Access Service (0x1800)", serviceResult.Status, serviceResult.ProtocolError);
                return;
            }

            if (serviceResult.Services.Count == 0)
            {
                device.CanRename = false;
                device.DisableReason = "Device does not expose Generic Access Service (0x1800).";
                return;
            }

            using var service = serviceResult.Services[0];
            var charResult = await service.GetCharacteristicsForUuidAsync(
                GattCharacteristicUuids.GapDeviceName,
                BluetoothCacheMode.Cached);

            if (charResult.Status != GattCommunicationStatus.Success)
            {
                device.CanRename = false;
                device.DisableReason = FormatGattFailure("Cannot query Device Name characteristic (0x2A00)", charResult.Status, charResult.ProtocolError);
                return;
            }

            if (charResult.Characteristics.Count == 0)
            {
                device.CanRename = false;
                device.DisableReason = "Device does not expose Device Name characteristic (0x2A00).";
                return;
            }

            var nameChar = charResult.Characteristics[0];
            bool canWrite =
                nameChar.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write) ||
                nameChar.CharacteristicProperties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse);

            if (canWrite)
            {
                device.CanRename = true;
                device.RenameCapability = BleGattCapability;
                device.DisableReason = string.Empty;
            }
            else
            {
                device.CanRename = false;
                device.DisableReason = "Device Name characteristic (0x2A00) is read-only on this device.";
            }
        }

        public async Task<RenameResult> RenameDeviceAsync(BluetoothDevice device, string newName)
        {
            if (device == null)
            {
                return RenameResult.Fail("No device selected.");
            }

            string trimmedName = newName?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(trimmedName))
            {
                return RenameResult.Fail("New device name cannot be empty.");
            }

            if (!device.IsPaired)
            {
                return RenameResult.Fail("Device must be paired to push a new name.");
            }

            if (device.Address == 0)
            {
                return RenameResult.Fail("Device Bluetooth address is unavailable.");
            }

            if (!device.CanRename)
            {
                string reason = string.IsNullOrWhiteSpace(device.DisableReason)
                    ? "Remote renaming is not supported by this device."
                    : device.DisableReason;
                return RenameResult.Fail(reason);
            }

            if (!string.IsNullOrEmpty(device.HidPath))
            {
                return await AppleHidNameService.WriteDeviceNameAsync(device, trimmedName);
            }

            if (!string.IsNullOrEmpty(device.BleId))
            {
                return await WriteBleDeviceNameAsync(device, trimmedName);
            }

            return RenameResult.Fail("No supported remote rename transport is available for this device.");
        }

        private static async Task<RenameResult> WriteBleDeviceNameAsync(BluetoothDevice device, string newName)
        {
            try
            {
                using var bleDevice = await BluetoothLEDevice.FromIdAsync(device.BleId);
                if (bleDevice == null)
                {
                    return RenameResult.Fail("Unable to open BLE device handle.");
                }

                var serviceResult = await bleDevice.GetGattServicesForUuidAsync(
                    GattServiceUuids.GenericAccess,
                    BluetoothCacheMode.Uncached);

                if (serviceResult.Status != GattCommunicationStatus.Success || serviceResult.Services.Count == 0)
                {
                    return RenameResult.Fail(
                        FormatGattFailure("Generic Access Service (0x1800) unavailable", serviceResult.Status, serviceResult.ProtocolError));
                }

                using var service = serviceResult.Services[0];
                var charResult = await service.GetCharacteristicsForUuidAsync(
                    GattCharacteristicUuids.GapDeviceName,
                    BluetoothCacheMode.Uncached);

                if (charResult.Status != GattCommunicationStatus.Success || charResult.Characteristics.Count == 0)
                {
                    return RenameResult.Fail(
                        FormatGattFailure("Device Name characteristic (0x2A00) unavailable", charResult.Status, charResult.ProtocolError));
                }

                var nameChar = charResult.Characteristics[0];
                using var writer = new DataWriter { UnicodeEncoding = UnicodeEncoding.Utf8 };
                writer.WriteString(newName);
                IBuffer buffer = writer.DetachBuffer();

                bool writeSucceeded = false;
                bool writeWithResponse = false;

                if (nameChar.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write))
                {
                    var result = await nameChar.WriteValueWithResultAsync(buffer, GattWriteOption.WriteWithResponse);
                    if (result.Status != GattCommunicationStatus.Success)
                    {
                        return RenameResult.Fail(
                            FormatGattFailure("Failed to write Device Name (0x2A00)", result.Status, result.ProtocolError));
                    }

                    writeSucceeded = true;
                    writeWithResponse = true;
                }
                else if (nameChar.CharacteristicProperties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse))
                {
                    var status = await nameChar.WriteValueAsync(buffer, GattWriteOption.WriteWithoutResponse);
                    if (status != GattCommunicationStatus.Success)
                    {
                        return RenameResult.Fail(
                            FormatGattFailure("Failed to write Device Name (0x2A00)", status, null));
                    }

                    writeSucceeded = true;
                }
                else
                {
                    return RenameResult.Fail("Device Name characteristic (0x2A00) is read-only on this device.");
                }

                if (writeSucceeded)
                {
                    // Re-open an uncached connection to verify the device actually reports the new name.
                    await Task.Delay(300);
                    var (readOk, readBack, readError) = await ReReadBleDeviceNameAsync(device.BleId);
                    if (readOk && string.Equals(readBack, newName, StringComparison.Ordinal))
                    {
                        return RenameResult.Ok($"Verified: device now reports '{readBack}' via GATT 0x2A00.");
                    }

                    if (readOk && !string.IsNullOrEmpty(readBack))
                    {
                        return RenameResult.Fail(
                            $"Write succeeded, but after reconnecting the device still reports '{readBack}' instead of '{newName}'.");
                    }

                    string mode = writeWithResponse ? "write with response" : "write without response";
                    string detail = string.IsNullOrEmpty(readError) ? string.Empty : $" ({readError})";
                    return RenameResult.Ok(
                        $"Sent '{newName}' via GATT 0x2A00 ({mode}), but could not read it back to verify{detail}.");
                }

                return RenameResult.Fail("Failed to write Device Name (0x2A00).");
            }
            catch (Exception ex)
            {
                return RenameResult.Fail("Unexpected error while writing device name.", ex.Message);
            }
        }

        private static async Task<(bool Success, string? Name, string? Error)> ReReadBleDeviceNameAsync(string bleId)
        {
            try
            {
                using var bleDevice = await BluetoothLEDevice.FromIdAsync(bleId);
                if (bleDevice == null)
                {
                    return (false, null, "unable to reopen BLE device handle");
                }

                var serviceResult = await bleDevice.GetGattServicesForUuidAsync(
                    GattServiceUuids.GenericAccess,
                    BluetoothCacheMode.Uncached);

                if (serviceResult.Status != GattCommunicationStatus.Success || serviceResult.Services.Count == 0)
                {
                    return (false, null, FormatGattFailure("0x1800 unavailable", serviceResult.Status, serviceResult.ProtocolError));
                }

                using var service = serviceResult.Services[0];
                var charResult = await service.GetCharacteristicsForUuidAsync(
                    GattCharacteristicUuids.GapDeviceName,
                    BluetoothCacheMode.Uncached);

                if (charResult.Status != GattCommunicationStatus.Success || charResult.Characteristics.Count == 0)
                {
                    return (false, null, FormatGattFailure("0x2A00 unavailable", charResult.Status, charResult.ProtocolError));
                }

                var readResult = await charResult.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached);
                if (readResult.Status != GattCommunicationStatus.Success)
                {
                    return (false, null, FormatGattFailure("0x2A00 read failed", readResult.Status, readResult.ProtocolError));
                }

                byte[] bytes = new byte[readResult.Value.Length];
                using var reader = DataReader.FromBuffer(readResult.Value);
                reader.ReadBytes(bytes);
                string name = Encoding.UTF8.GetString(bytes).TrimEnd('\0');
                return (true, name, null);
            }
            catch (Exception ex)
            {
                return (false, null, ex.Message);
            }
        }

        private static string FormatGattFailure(string context, GattCommunicationStatus status, byte? protocolError)
        {
            if (protocolError.HasValue)
            {
                return $"{context}: {status} (ATT error 0x{protocolError.Value:X2}).";
            }

            return $"{context}: {status}.";
        }
    }
}
