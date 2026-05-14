namespace BlueNamer.Models
{
    public enum BluetoothProtocol
    {
        Classic,
        LowEnergy,
        DualMode
    }

    public class BluetoothDevice
    {
        public string Id { get; set; } = string.Empty;
        public string BleId { get; set; } = string.Empty;
        public string HidPath { get; set; } = string.Empty;
        public byte HidReportId { get; set; }
        public int HidReportLength { get; set; }
        public string Name { get; set; } = string.Empty;
        public ulong Address { get; set; }
        public BluetoothProtocol Protocol { get; set; } = BluetoothProtocol.Classic;
        public bool IsConnected { get; set; }
        public bool IsPaired { get; set; }
        public bool CanRename { get; set; }
        public string RenameCapability { get; set; } = string.Empty;
        public string DisableReason { get; set; } = string.Empty;
    }
}
