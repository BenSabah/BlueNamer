using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BlueNamer.Models;

namespace BlueNamer.Services
{
    public interface IBluetoothService : IDisposable
    {
        event EventHandler? DevicesChanged;
        Task<IEnumerable<BluetoothDevice>> GetDevicesAsync();
        Task<RenameResult> RenameDeviceAsync(BluetoothDevice device, string newName);
        void StartWatching();
        void StopWatching();
    }
}
