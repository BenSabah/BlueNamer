using System.Windows;
using BlueNamer.ViewModels;

namespace BlueNamer
{
    public partial class MainWindow : Window
    {
        public MainWindow(MainViewModel viewModel)
        {
            InitializeComponent();
            ViewModel = viewModel;
            DataContext = viewModel;

            Closed += (_, _) => ViewModel.StopWatching();

            _ = ViewModel.InitializeAsync();
        }

        public MainViewModel ViewModel { get; }
    }
}
