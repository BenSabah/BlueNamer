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

            this.Closed += (_, _) => ViewModel.StopWatching();

            _ = ViewModel.InitializeAsync();
        }

        public MainViewModel ViewModel { get; }
    }
}
