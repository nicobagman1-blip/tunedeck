using System.Collections.ObjectModel;
using TuneDeck.Core;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Transfers;
using TuneDeck.Core.Trash;

namespace TuneDeck.App.ViewModels;

/// <summary>State of the main window: which player is connected, what it holds, and the transfer queue.</summary>
public sealed class MainViewModel : ObservableObject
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
    private bool _rereadPending;
    private bool _isQueueRunning;
    private string _queueSummary = string.Empty;
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);
    private readonly PlayerConnection _connection;
    private readonly TransferQueue _queue;
    private readonly IAppLog _log;
    private readonly SynchronizationContext _ui;

    /// <summary>Creates the view model on the UI thread.</summary>
    /// <param name="connection">Tracks the connected player.</param>
    /// <param name="queue">Runs changes to the player.</param>
    /// <param name="trash">The local trash.</param>
    /// <param name="log">Where device errors are recorded.</param>
    public MainViewModel(PlayerConnection connection, TransferQueue queue, TrashStore trash, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(queue);
        _connection = connection;
        _queue = queue;
        _log = log;
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Create the view model on the UI thread.");
        Trash = new TrashViewModel(trash, log);
        Trash.Reload();
        queue.Finished += (_, e) => _ui.Post(_ => OnQueueFinished(e.Summary), null);
    }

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

    /// <summary>The Trash tab.</summary>
    public TrashViewModel Trash { get; }

    /// <summary>Items in the transfer queue panel (Q13).</summary>
    public ObservableCollection<TransferItem> Transfers { get; } = [];

    /// <summary>True while the queue works.</summary>
    public bool IsQueueRunning { get => _isQueueRunning; private set => Set(ref _isQueueRunning, value); }

    /// <summary>What the queue did, or that it is working.</summary>
    public string QueueSummary { get => _queueSummary; private set => Set(ref _queueSummary, value); }

    /// <summary>True when the queue panel has something to show.</summary>
    public bool HasTransfers => Transfers.Count > 0;

    /// <summary>The playable formats, for the "Add files" dialog filter; empty when no player is connected.</summary>
    public IReadOnlyList<string> Formats => _shown?.Capability.Formats ?? [];

    /// <summary>Queues files and folders from the PC to be added to a folder.</summary>
    /// <param name="localPaths">Files and folders on the PC.</param>
    /// <param name="targetFolder">Folder on the player.</param>
    public void Add(IEnumerable<string> localPaths, string targetFolder) =>
        Plan(player => TransferPlanner.Add(player, localPaths, targetFolder));

    /// <summary>Queues creating a folder.</summary>
    /// <param name="parent">Folder to create it in.</param>
    /// <param name="name">Name of the new folder.</param>
    public void NewFolder(string parent, string name) => Plan(player => [TransferPlanner.NewFolder(player, parent, name)]);

    /// <summary>Queues renaming a file or folder.</summary>
    /// <param name="node">The file or folder.</param>
    /// <param name="newName">The new name.</param>
    public void Rename(NodeViewModel node, string newName)
    {
        ArgumentNullException.ThrowIfNull(node);
        Plan(player => [TransferPlanner.Rename(player, node.Node, newName)]);
    }

    /// <summary>Queues moving a file or folder.</summary>
    /// <param name="node">The file or folder.</param>
    /// <param name="targetFolder">Folder to move it into.</param>
    public void Move(NodeViewModel node, string targetFolder)
    {
        ArgumentNullException.ThrowIfNull(node);
        Plan(player => [TransferPlanner.Move(player, node.Node, targetFolder)]);
    }

    /// <summary>Queues deleting a file or folder (to the trash).</summary>
    /// <param name="node">The file or folder.</param>
    public void Delete(NodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        Plan(player => [TransferPlanner.Delete(player, node.Node)]);
    }

    /// <summary>Queues putting files from the trash back on the player.</summary>
    /// <param name="entries">Trash entries.</param>
    public void Restore(IEnumerable<TrashEntry> entries) =>
        Plan(player => entries.Select(entry => TransferPlanner.Restore(player, entry)).ToList());

    /// <summary>Stops the queue after the current file.</summary>
    public void StopQueue() => _queue.Stop();

    /// <summary>Removes finished items from the queue panel.</summary>
    public void ClearFinished()
    {
        _queue.ClearFinished();
        foreach (TransferItem item in Transfers.Where(i => i.IsFinished).ToList())
        {
            Transfers.Remove(item);
        }

        if (Transfers.Count == 0)
        {
            QueueSummary = string.Empty;
        }

        Raise(nameof(HasTransfers));
    }

    /// <summary>
    /// Re-checks the plugged-in devices off the UI thread. Calls that arrive while one is running
    /// are folded into one more pass, so a burst of device notifications costs at most two.
    /// </summary>
    /// <param name="reread">Read the connected player again, after changes were made to it.</param>
    public async Task RefreshAsync(bool reread = false)
    {
        _rereadPending |= reread;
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
                bool rereadNow = _rereadPending;
                _rereadPending = false;
                try
                {
                    RefreshResult result = await Task.Run(() => _connection.Refresh(rereadNow)).ConfigureAwait(true);
                    Show(result.Snapshot);
                }
                catch (DeviceException ex)
                {
                    _log.Failure("Reading the player failed.", ex);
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

        string? selected = Areas.Select(a => a.Selected?.Path).FirstOrDefault(p => p is not null);
        _shown = snapshot;
        Title = Product.WindowTitle(snapshot.Device.FriendlyName);
        IReadOnlyList<(string Path, bool AllowsAdding)> rules = TransferRules.Areas(snapshot.Capability);
        Areas = snapshot.Areas
            .Select((a, i) => new AreaViewModel(a, rules[i].AllowsAdding, _expanded, selected))
            .ToList();
        Raise(nameof(Formats));
        Device = new DeviceViewModel(snapshot);
        CanRetry = false;
        IsConnected = true;
    }

    private void Plan(Func<DeviceSnapshot, IReadOnlyList<TransferItem>> plan)
    {
        if (_shown is null)
        {
            return;
        }

        IReadOnlyList<TransferItem> items = plan(_shown);
        foreach (TransferItem item in items)
        {
            Transfers.Add(item);
        }

        Raise(nameof(HasTransfers));
        _queue.Enqueue(items);
        IsQueueRunning = _queue.IsRunning;
        QueueSummary = IsQueueRunning
            ? "Working… You can keep browsing; the tree updates when the queue is done."
            : Core.Transfers.QueueSummary.Of(QueueOutcome.Completed, Transfers).Text;
    }

    private void OnQueueFinished(QueueSummary summary)
    {
        IsQueueRunning = _queue.IsRunning;
        if (!IsQueueRunning)
        {
            QueueSummary = summary.Text;
        }

        Trash.Reload();
        _ = RefreshAsync(reread: true);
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
