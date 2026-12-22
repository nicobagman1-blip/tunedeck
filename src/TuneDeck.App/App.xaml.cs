using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using TuneDeck.App.ViewModels;
using TuneDeck.Core;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Transfers;
using TuneDeck.Core.Trash;
using TuneDeck.Device;
using TuneDeck.Tags;

namespace TuneDeck.App;

/// <summary>Application entry point: wires the log, the device adapter and the main window.</summary>
[SuppressMessage("Design", "CA1001", Justification = "WPF owns the Application lifetime; the queue and connection are disposed in OnExit.")]
public partial class App : Application
{
    private const string GenericError = "Something went wrong. Details were saved to the log.";

    private FileLog? _log;
    private PlayerConnection? _connection;
    private TransferQueue? _queue;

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

        FileLog log = _log;
        var trash = new TrashStore(TrashStore.DefaultDirectory, TimeProvider.System, log);
        _ = Task.Run(trash.Purge);
        string staging = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Product.Name, "Staging");
        _ = Task.Run(() => StagingFolder.Purge(staging, TimeProvider.System, log));
        var tags = new AtlTagFiles();
        PlayerOperations Operations(Core.Devices.IDeviceStorage storage, Core.Capabilities.DeviceCapability capability) =>
            new(storage, capability, trash, staging, tags, log);
        _connection = new PlayerConnection(new MediaDeviceDiscovery(), log);
        _queue = new TransferQueue(_connection, Operations, log);
        var window = new MainWindow(new MainViewModel(_connection, _queue, Operations, tags, trash, log));
        MainWindow = window;
        window.Show();
    }

    /// <inheritdoc/>
    protected override void OnExit(ExitEventArgs e)
    {
        _queue?.Dispose();
        _connection?.Dispose();
        _log?.Info($"{Product.Name} closed.");
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Users get a generic message; the details go only to the log (ADR 0004, OWASP A10).
        _log?.Failure("Unexpected error.", e.Exception);
        MessageBox.Show($"{GenericError}\n\nThe log folder: {FileLog.DefaultDirectory}", Product.Name, MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
