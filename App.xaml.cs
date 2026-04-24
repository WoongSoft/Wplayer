using System;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace ID660
{
    public partial class App : Application
    {
        private ServiceProvider? serviceProvider;
        private ResourceDictionary? currentThemeDictionary;

        public ThemeMode CurrentThemeMode { get; private set; } = ThemeMode.Dark;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            currentThemeDictionary = GetThemeDictionary();
            ApplyTheme(ThemeMode.Dark);

            var services = new ServiceCollection();
            ConfigureServices(services);
            serviceProvider = services.BuildServiceProvider();

            var mainWindow = serviceProvider.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            serviceProvider?.Dispose();
            base.OnExit(e);
        }

        private static void ConfigureServices(IServiceCollection services)
        {
            services.AddSingleton<IFileDialogService, FileDialogService>();
            services.AddSingleton<IVideoPlaybackService, VideoPlaybackService>();
            services.AddSingleton<IVideoExportService, VideoExportService>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<MainWindow>();
            services.AddTransient<VideoExportDialogViewModel>();
        }

        public void ApplyTheme(ThemeMode mode)
        {
            var themeSource = new Uri($"Themes/{mode}Theme.xaml", UriKind.Relative);
            var themeDictionary = new ResourceDictionary
            {
                Source = themeSource
            };

            var existingThemeDictionary = currentThemeDictionary ?? GetThemeDictionary();
            if (existingThemeDictionary is not null)
            {
                Resources.MergedDictionaries.Remove(existingThemeDictionary);
            }

            Resources.MergedDictionaries.Insert(0, themeDictionary);
            currentThemeDictionary = themeDictionary;
            CurrentThemeMode = mode;
        }

        private ResourceDictionary? GetThemeDictionary()
        {
            foreach (var dictionary in Resources.MergedDictionaries)
            {
                if (dictionary.Contains("ThemeDictionaryMarker"))
                {
                    return dictionary;
                }
            }

            return null;
        }
    }
}
