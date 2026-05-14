using System.Collections.Generic;
using System.Threading.Tasks;
using BlueNamer.Models;

namespace BlueNamer.Services
{
    public interface IBluetoothService
    {
        Task<IEnumerable<BluetoothDevice>> GetDevicesAsync();
        Task<RenameResult> RenameDeviceAsync(BluetoothDevice device, string newName);
    }
}
