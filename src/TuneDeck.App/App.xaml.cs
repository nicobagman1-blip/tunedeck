using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using TuneDeck.App.ViewModels;
using TuneDeck.Core;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Logging;
using TuneDeck.Device;

namespace TuneDeck.App;

/// <summary>Application entry point: wires the log, the device adapter and the main window.</summary>
[SuppressMessage("Design", "CA1001", Justification = "WPF owns the Application lifetime; the connection is disposed in OnExit.")]
public partial class App : Application
{
    private const string GenericError = "Something went wrong. Details were saved to the log.";

    private FileLog? _log;
    private PlayerConnection? _connection;

    /// <inheritdoc/>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _log = new FileLog(FileLog.DefaultDirectory, TimeProvider.System);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            _log.Failure("Unhandled error; the app is closing.", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _log.Failure("Unobserved background error.", args.Exception);
            args.SetObserved();
        };

        string version = typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
        _log.Info($"{Product.Name} {version} started.");

        _connection = new PlayerConnection(new MediaDeviceDiscovery(), _log);
        var window = new MainWindow(new MainViewModel(_connection, _log));
        MainWindow = window;
        window.Show();
    }

    /// <inheritdoc/>
    protected override void OnExit(ExitEventArgs e)
    {
        _connection?.Dispose();
        _log?.Info($"{Product.Name} closed.");
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Users get a generic message; the details go only to the log (ADR 0004, OWASP A10).
        _log?.Failure("Unexpected error.", e.Exception);
        MessageBox.Show(GenericError, Product.Name, MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
