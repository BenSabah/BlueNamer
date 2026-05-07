using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using BlueNamer.Services;

namespace BlueNamer.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        private readonly IBluetoothService _bluetoothService;
        private readonly ISettingsService _settingsService;
        private bool _isBusy;
        private string _statusMessage = "Ready";

        public MainViewModel(IBluetoothService bluetoothService, ISettingsService settingsService)
        {
            _bluetoothService = bluetoothService;
            _settingsService = settingsService;
            
            RefreshCommand = new RelayCommand(async _ => await RefreshDevicesAsync());
            RenameCommand = new RelayCommand<BluetoothDeviceViewModel>(async device => await RenameDeviceAsync(device), device => device?.CanRename ?? false);
        }

        public ObservableCollection<BluetoothDeviceViewModel> Devices { get; } = new();

        public bool IsBusy
        {
            get => _isBusy;
            set => SetProperty(ref _isBusy, value);
        }

        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        public ICommand RefreshCommand { get; }
        public ICommand RenameCommand { get; }

        public async Task RefreshDevicesAsync()
        {
            IsBusy = true;
            StatusMessage = "Refreshing devices...";
            Devices.Clear();

            var devices = await _bluetoothService.GetDevicesAsync();
            foreach (var device in devices)
            {
                Devices.Add(new BluetoothDeviceViewModel(device));
            }

            IsBusy = false;
            StatusMessage = $"Found {Devices.Count} devices.";
        }

        private async Task RenameDeviceAsync(BluetoothDeviceViewModel? deviceVM)
        {
            if (deviceVM == null) return;

            IsBusy = true;
            StatusMessage = $"Renaming {deviceVM.Name} to {deviceVM.NewName}...";

            bool success = await _bluetoothService.RenameDeviceAsync(deviceVM.Model, deviceVM.NewName);
            
            if (success)
            {
                StatusMessage = "Rename successful. Note: You may need to reconnect the device to see changes.";
                await RefreshDevicesAsync();
            }
            else
            {
                StatusMessage = "Rename failed. Make sure you have the necessary permissions.";
            }

            IsBusy = false;
        }
    }
}
