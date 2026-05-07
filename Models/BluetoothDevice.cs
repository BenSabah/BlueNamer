namespace BlueNamer.Models
{
    public class BluetoothDevice
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public ulong Address { get; set; }
        public bool IsConnected { get; set; }
        public bool IsPaired { get; set; }
        public bool CanRename => IsPaired;
        public string DisableReason => IsPaired ? string.Empty : "Device must be paired to be renamed.";
    }
}
