using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using BlueNamer.Services;

namespace BlueNamer.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        private const string ShowUnsupportedDevicesKey = "ShowUnsupportedDevices";

        private readonly IBluetoothService _bluetoothService;
        private readonly ISettingsService _settingsService;
        private readonly List<BluetoothDeviceViewModel> _allDevices = new();
        private bool _isBusy;
        private bool _showUnsupportedDevices = true;
        private string _statusMessage = "Ready";

        public MainViewModel(IBluetoothService bluetoothService, ISettingsService settingsService)
        {
            _bluetoothService = bluetoothService;
            _settingsService = settingsService;

            RefreshCommand = new RelayCommand(async _ => await RefreshDevicesAsync());
            RenameCommand = new RelayCommand<BluetoothDeviceViewModel>(
                async device => await RenameDeviceAsync(device),
                device => device?.CanRename ?? false);
        }

        public ObservableCollection<BluetoothDeviceViewModel> Devices { get; } = new();

        public bool IsBusy
        {
            get => _isBusy;
            set => SetProperty(ref _isBusy, value);
        }

        public bool ShowUnsupportedDevices
        {
            get => _showUnsupportedDevices;
            set
            {
                if (SetProperty(ref _showUnsupportedDevices, value))
                {
                    _settingsService.Set(ShowUnsupportedDevicesKey, value);
                    ApplyDeviceFilter();
                }
            }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        public ICommand RefreshCommand { get; }
        public ICommand RenameCommand { get; }

        public async Task InitializeAsync()
        {
            await _settingsService.LoadAsync();
            _showUnsupportedDevices = _settingsService.Get(ShowUnsupportedDevicesKey, true);
            OnPropertyChanged(nameof(ShowUnsupportedDevices));

            await RefreshDevicesAsync();
        }

        public async Task RefreshDevicesAsync()
        {
            if (IsBusy) return;

            IsBusy = true;
            StatusMessage = "Scanning Bluetooth devices and checking remote rename support...";
            try
            {
                _allDevices.Clear();
                var devices = await _bluetoothService.GetDevicesAsync();
                foreach (var device in devices)
                {
                    _allDevices.Add(new BluetoothDeviceViewModel(device));
                }

                ApplyDeviceFilter();

                int supportedCount = _allDevices.Count(d => d.CanRename);
                StatusMessage = $"Found {_allDevices.Count} devices ({supportedCount} support remote rename).";
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void ApplyDeviceFilter()
        {
            Devices.Clear();
            var filtered = _showUnsupportedDevices
                ? _allDevices
                : _allDevices.Where(d => d.CanRename);

            foreach (var device in filtered)
            {
                Devices.Add(device);
            }
        }

        private async Task RenameDeviceAsync(BluetoothDeviceViewModel? deviceVM)
        {
            if (deviceVM == null || IsBusy) return;

            IsBusy = true;
            StatusMessage = $"Pushing name '{deviceVM.NewName}' to {deviceVM.Name}...";
            try
            {
                var result = await _bluetoothService.RenameDeviceAsync(deviceVM.Model, deviceVM.NewName);
                if (result.Success)
                {
                    StatusMessage = result.Message;
                }
                else
                {
                    StatusMessage = string.IsNullOrWhiteSpace(result.ErrorDetail)
                        ? result.Message
                        : $"{result.Message} ({result.ErrorDetail})";
                }
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
