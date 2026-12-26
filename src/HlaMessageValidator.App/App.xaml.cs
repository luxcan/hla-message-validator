using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.App.ViewModels;
using HlaMessageValidator.App.Views;
using HlaMessageValidator.Core.Configuration;

namespace HlaMessageValidator.App;

/// <summary>Starts the app and shows any error nothing else handled.</summary>
public partial class App : Application {
    protected override void OnStartup(StartupEventArgs e) {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        // .NET leaves out code pages such as windows-1252, which some XML FOMs declare.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        var file = new AppConfigFile(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory, "config.json"));
        AppConfig config;
        try {
            config = file.Load();
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            MessageBox.Show($"The app can't start, because its settings can't be read. Check that you can open the file below, then start the app again.\n\n{ex.Message}", "HLA Message Validator", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        ThemeManager.Initialize();
        ThemeManager.Apply(config.Theme);
        new MainWindow { DataContext = new MainViewModel(file, config) }.Show();
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e) {
        MessageBox.Show($"Something went wrong. If the app doesn't work as it should, restart it.\n\n{e.Exception.Message}", "HLA Message Validator", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
