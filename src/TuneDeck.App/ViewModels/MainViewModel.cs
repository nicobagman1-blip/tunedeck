using TuneDeck.Core;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;

namespace TuneDeck.App.ViewModels;

/// <summary>State of the main window: which player is connected and what it holds.</summary>
/// <param name="connection">Tracks the connected player.</param>
/// <param name="log">Where device errors are recorded.</param>
public sealed class MainViewModel(PlayerConnection connection, IAppLog log) : ObservableObject
{
    private const string NoPlayerTitle = "No Walkman connected";
    private const string NoPlayerMessage = "Plug in your Walkman with its USB cable. TuneDeck finds it on its own.";
    private const string ErrorTitle = "TuneDeck couldn't read the player";
    private const string ErrorMessage = "Unplug the player and plug it back in, or try again. Details were saved to the log.";

    private string _title = Product.WindowTitle(null);
    private bool _isConnected;
    private bool _isBusy;
    private bool _canRetry;
    private string _emptyTitle = NoPlayerTitle;
    private string _emptyMessage = NoPlayerMessage;
    private IReadOnlyList<AreaViewModel> _areas = [];
    private DeviceViewModel? _device;
    private DeviceSnapshot? _shown;
    private bool _refreshing;
    private bool _refreshAgain;

    /// <summary>Window title, with the player's name when connected.</summary>
    public string Title { get => _title; private set => Set(ref _title, value); }

    /// <summary>True when a player is connected and read.</summary>
    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (Set(ref _isConnected, value))
            {
                Raise(nameof(ShowEmptyState));
            }
        }
    }

    /// <summary>True when the empty or error state is shown instead of the tabs.</summary>
    public bool ShowEmptyState => !IsConnected;

    /// <summary>True while the player is being looked for or read.</summary>
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    /// <summary>True after an error, to offer "Try again".</summary>
    public bool CanRetry { get => _canRetry; private set => Set(ref _canRetry, value); }

    /// <summary>Heading of the empty or error state.</summary>
    public string EmptyTitle { get => _emptyTitle; private set => Set(ref _emptyTitle, value); }

    /// <summary>Text of the empty or error state.</summary>
    public string EmptyMessage { get => _emptyMessage; private set => Set(ref _emptyMessage, value); }

    /// <summary>Music, Audiobooks and Recordings tabs.</summary>
    public IReadOnlyList<AreaViewModel> Areas { get => _areas; private set => Set(ref _areas, value); }

    /// <summary>The Device page, or null when no player is connected.</summary>
    public DeviceViewModel? Device { get => _device; private set => Set(ref _device, value); }

    /// <summary>
    /// Re-checks the plugged-in devices off the UI thread. Calls that arrive while one is running
    /// are folded into one more pass, so a burst of device notifications costs at most two.
    /// </summary>
    public async Task RefreshAsync()
    {
        if (_refreshing)
        {
            _refreshAgain = true;
            return;
        }

        _refreshing = true;
        IsBusy = true;
        try
        {
            do
            {
                _refreshAgain = false;
                try
                {
                    RefreshResult result = await Task.Run(connection.Refresh).ConfigureAwait(true);
                    Show(result.Snapshot);
                }
                catch (DeviceException ex)
                {
                    log.Failure("Reading the player failed.", ex);
                    ShowError();
                }
            }
            while (_refreshAgain);
        }
        finally
        {
            _refreshing = false;
            IsBusy = false;
        }
    }

    private void Show(DeviceSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            ShowEmpty(NoPlayerTitle, NoPlayerMessage, canRetry: false);
            return;
        }

        if (ReferenceEquals(_shown, snapshot))
        {
            return;
        }

        _shown = snapshot;
        Title = Product.WindowTitle(snapshot.Device.FriendlyName);
        Areas = snapshot.Areas.Select(a => new AreaViewModel(a)).ToList();
        Device = new DeviceViewModel(snapshot);
        CanRetry = false;
        IsConnected = true;
    }

    private void ShowError() => ShowEmpty(ErrorTitle, ErrorMessage, canRetry: true);

    private void ShowEmpty(string title, string message, bool canRetry)
    {
        _shown = null;
        Title = Product.WindowTitle(null);
        IsConnected = false;
        Areas = [];
        Device = null;
        EmptyTitle = title;
        EmptyMessage = message;
        CanRetry = canRetry;
    }
}
