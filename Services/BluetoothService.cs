using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
using BlueNamer.Models;
using BluetoothDevice = BlueNamer.Models.BluetoothDevice;
using WinRtBluetoothDevice = Windows.Devices.Bluetooth.BluetoothDevice;

namespace BlueNamer.Services
{
    public class BluetoothService : IBluetoothService
    {
        private const string BleGattCapability = "BLE GATT Device Name (0x2A00)";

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

                    existing.CanRename = device.CanRename;
                    existing.RenameCapability = device.RenameCapability;
                    existing.DisableReason = device.DisableReason;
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

            device.DisableReason =
                "Classic Bluetooth has no standard command to write a name into the device hardware; vendor-specific protocols (e.g., Apple HID/AAP) are not yet supported.";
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

            if (!device.CanRename || string.IsNullOrEmpty(device.BleId))
            {
                string reason = string.IsNullOrWhiteSpace(device.DisableReason)
                    ? "Remote renaming is not supported by this device."
                    : device.DisableReason;
                return RenameResult.Fail(reason);
            }

            return await WriteBleDeviceNameAsync(device, trimmedName);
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

                if (nameChar.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write))
                {
                    var result = await nameChar.WriteValueWithResultAsync(buffer, GattWriteOption.WriteWithResponse);
                    if (result.Status == GattCommunicationStatus.Success)
                    {
                        return RenameResult.Ok($"Pushed '{newName}' to device via GATT 0x2A00. Re-pair if Windows keeps displaying the cached name.");
                    }

                    return RenameResult.Fail(
                        FormatGattFailure("Failed to write Device Name (0x2A00)", result.Status, result.ProtocolError));
                }

                if (nameChar.CharacteristicProperties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse))
                {
                    var status = await nameChar.WriteValueAsync(buffer, GattWriteOption.WriteWithoutResponse);
                    if (status == GattCommunicationStatus.Success)
                    {
                        return RenameResult.Ok($"Sent '{newName}' to device via GATT 0x2A00 (write without response). Re-pair if Windows keeps displaying the cached name.");
                    }

                    return RenameResult.Fail(
                        FormatGattFailure("Failed to write Device Name (0x2A00)", status, null));
                }

                return RenameResult.Fail("Device Name characteristic (0x2A00) is read-only on this device.");
            }
            catch (Exception ex)
            {
                return RenameResult.Fail("Unexpected error while writing device name.", ex.Message);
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
