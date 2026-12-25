using System.Windows;
using BlueNamer.Services;
using BlueNamer.ViewModels;

namespace BlueNamer
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var viewModel = new MainViewModel(new BluetoothService(), new SettingsService());
            var window = new MainWindow(viewModel);
            window.Show();
        }
    }
}
