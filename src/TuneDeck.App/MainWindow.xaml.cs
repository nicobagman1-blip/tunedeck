using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using TuneDeck.App.ViewModels;

namespace TuneDeck.App;

/// <summary>Main window: the player's tabs and Device page; follows plug and unplug.</summary>
public partial class MainWindow : Window
{
    private const int WmDeviceChange = 0x0219;

    private readonly MainViewModel _viewModel;

    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan FollowUpDelay = TimeSpan.FromSeconds(3);

    // Windows sends several device-change messages per plug; wait for the burst to settle.
    // A second pass catches a device that WPD still listed during the first one.
    private readonly DispatcherTimer _settle = new() { Interval = SettleDelay };
    private int _passesLeft;

    /// <summary>Creates the window.</summary>
    /// <param name="viewModel">The window's state.</param>
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _settle.Tick += OnSettled;
        Loaded += async (_, _) => await _viewModel.RefreshAsync().ConfigureAwait(true);
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        _settle.Stop();
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmDeviceChange)
        {
            _passesLeft = 2;
            _settle.Stop();
            _settle.Interval = SettleDelay;
            _settle.Start();
        }

        return IntPtr.Zero;
    }

    private async void OnSettled(object? sender, EventArgs e)
    {
        _settle.Stop();
        if (--_passesLeft > 0)
        {
            _settle.Interval = FollowUpDelay;
            _settle.Start();
        }

        await _viewModel.RefreshAsync().ConfigureAwait(true);
    }

    private async void OnRetryClick(object sender, RoutedEventArgs e) =>
        await _viewModel.RefreshAsync().ConfigureAwait(true);
}
