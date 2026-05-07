using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using BlueNamer.Models;

namespace BlueNamer.Services
{
    public class BluetoothService : IBluetoothService
    {
        // Win32 API Definitions
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BLUETOOTH_DEVICE_INFO
        {
            public uint dwSize;
            public ulong Address;
            public uint ulClassofDevice;
            public bool fConnected;
            public bool fRemembered;
            public bool fAuthenticated;
            public SYSTEMTIME stLastSeen;
            public SYSTEMTIME stLastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)]
            public string szName;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEMTIME
        {
            public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
        }

        [DllImport("bthprops.cpl", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint BluetoothUpdateDeviceRecord(ref BLUETOOTH_DEVICE_INFO pbtdi);

        public async Task<IEnumerable<BluetoothDevice>> GetDevicesAsync()
        {
            var devices = new List<BluetoothDevice>();
            
            // Selector for Bluetooth Classic and BLE devices
            string selector = BluetoothDevice.GetDeviceSelector();
            var deviceInfos = await DeviceInformation.FindAllAsync(selector);

            foreach (var info in deviceInfos)
            {
                // We try to get more details via BluetoothDevice class
                try 
                {
                    var bluetoothDevice = await BluetoothDevice.FromIdAsync(info.Id);
                    if (bluetoothDevice != null)
                    {
                        devices.Add(new BluetoothDevice
                        {
                            Id = info.Id,
                            Name = info.Name,
                            Address = bluetoothDevice.BluetoothAddress,
                            IsConnected = bluetoothDevice.ConnectionStatus == BluetoothConnectionStatus.Connected,
                            IsPaired = info.Pairing.IsPaired
                        });
                    }
                }
                catch
                {
                    // Fallback for devices that don't support full WinRT BluetoothDevice properties
                    devices.Add(new BluetoothDevice
                    {
                        Id = info.Id,
                        Name = info.Name,
                        IsPaired = info.Pairing.IsPaired
                    });
                }
            }

            return devices;
        }

        public Task<bool> RenameDeviceAsync(BluetoothDevice device, string newName)
        {
            if (!device.IsPaired || device.Address == 0)
            {
                return Task.FromResult(false);
            }

            var deviceInfo = new BLUETOOTH_DEVICE_INFO();
            deviceInfo.dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO));
            deviceInfo.Address = device.Address;
            deviceInfo.szName = newName;

            // Note: BluetoothUpdateDeviceRecord only updates the local name record.
            // Some devices might need a reconnect to reflect this in the UI.
            uint result = BluetoothUpdateDeviceRecord(ref deviceInfo);
            
            return Task.FromResult(result == 0);
        }
    }
}
