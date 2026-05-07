using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using System;
using BlueNamer.Services;
using BlueNamer.ViewModels;

namespace BlueNamer
{
    public partial class App : Application
    {
        public App()
        {
            this.InitializeComponent();
            
            var services = new ServiceCollection();
            ConfigureServices(services);
            Services = services.BuildServiceProvider();
        }

        public IServiceProvider Services { get; }

        public static new App Current => (App)Application.Current;

        private void ConfigureServices(IServiceCollection services)
        {
            // Services
            services.AddSingleton<IBluetoothService, BluetoothService>();
            services.AddSingleton<ISettingsService, SettingsService>();

            // ViewModels
            services.AddTransient<MainViewModel>();
        }

        protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
        {
            m_window = new MainWindow();
            m_window.Activate();
        }

        private Window? m_window;
    }
}
