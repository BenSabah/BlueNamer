using BlueNamer.Models;

namespace BlueNamer.ViewModels
{
    public class BluetoothDeviceViewModel : ViewModelBase
    {
        private readonly BluetoothDevice _model;
        private string _newName;

        public BluetoothDeviceViewModel(BluetoothDevice model)
        {
            _model = model;
            _newName = model.Name;
        }

        public string Id => _model.Id;
        public string Name => _model.Name;
        public bool IsConnected => _model.IsConnected;
        public bool IsPaired => _model.IsPaired;
        public bool CanRename => _model.CanRename;
        public string DisableReason => _model.DisableReason;

        public string NewName
        {
            get => _newName;
            set => SetProperty(ref _newName, value);
        }

        public BluetoothDevice Model => _model;
    }
}
