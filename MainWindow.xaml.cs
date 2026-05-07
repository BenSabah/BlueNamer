using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using BlueNamer.ViewModels;

namespace BlueNamer
{
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            this.InitializeComponent();
            ViewModel = App.Current.Services.GetRequiredService<MainViewModel>();
            RootGrid.DataContext = ViewModel;
            
            // Initial refresh
            _ = ViewModel.RefreshDevicesAsync();
        }

        public MainViewModel ViewModel { get; }
    }
}
