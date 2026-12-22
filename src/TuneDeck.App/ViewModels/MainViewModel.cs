using System.Collections.ObjectModel;
using TuneDeck.Core;
using TuneDeck.Core.Arrange;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Tags;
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
    private bool _canOpenLog;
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
    private int _selectedTab;
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);
    private readonly PlayerConnection _connection;
    private readonly TransferQueue _queue;
    private readonly Func<IDeviceStorage, DeviceCapability, PlayerOperations> _operations;
    private readonly IAppLog _log;
    private readonly SynchronizationContext _ui;

    /// <summary>Creates the view model on the UI thread.</summary>
    /// <param name="connection">Tracks the connected player.</param>
    /// <param name="queue">Runs changes to the player.</param>
    /// <param name="operations">Makes the operations for the player's storage, for reading tags.</param>
    /// <param name="tagFiles">Reads tags of files on the PC, for "Add with tags".</param>
    /// <param name="trash">The local trash.</param>
    /// <param name="log">Where device errors are recorded.</param>
    public MainViewModel(
        PlayerConnection connection,
        TransferQueue queue,
        Func<IDeviceStorage, DeviceCapability, PlayerOperations> operations,
        ITagFiles tagFiles,
        TrashStore trash,
        IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(queue);
        _connection = connection;
        _queue = queue;
        _operations = operations;
        TagFiles = tagFiles;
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

    /// <summary>True after an error, to offer the log folder the message points to.</summary>
    public bool CanOpenLog { get => _canOpenLog; private set => Set(ref _canOpenLog, value); }

    /// <summary>Heading of the empty or error state.</summary>
    public string EmptyTitle { get => _emptyTitle; private set => Set(ref _emptyTitle, value); }

    /// <summary>Text of the empty or error state.</summary>
    public string EmptyMessage { get => _emptyMessage; private set => Set(ref _emptyMessage, value); }

    /// <summary>Music, Audiobooks and Recordings tabs.</summary>
    public IReadOnlyList<AreaViewModel> Areas { get => _areas; private set => Set(ref _areas, value); }

    /// <summary>Index of the tab shown: Music, Audiobooks, Recordings, Trash, Device.</summary>
    public int SelectedTab { get => _selectedTab; set => Set(ref _selectedTab, value); }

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

    /// <summary>Reads tags of files on the PC (read-only), for "Add with tags".</summary>
    public ITagFiles TagFiles { get; }

    /// <summary>The log, for dialogs that read files.</summary>
    public IAppLog Log => _log;

    /// <summary>The playable formats, for the "Add files" dialog filter; empty when no player is connected.</summary>
    public IReadOnlyList<string> Formats => _shown?.Capability.Formats ?? [];

    /// <summary>Queues files and folders from the PC to be added to a folder.</summary>
    /// <param name="localPaths">Files and folders on the PC.</param>
    /// <param name="targetFolder">Folder on the player.</param>
    public void Add(IEnumerable<string> localPaths, string targetFolder) =>
        Plan(player => TransferPlanner.Add(player, localPaths, targetFolder));

    /// <summary>Queues adding files with their tags changed first.</summary>
    /// <param name="files">Files on the PC, each with its tag change or null.</param>
    /// <param name="targetFolder">Folder on the player.</param>
    public void AddWithTags(IReadOnlyList<(string File, TagEdit? Edit)> files, string targetFolder) =>
        Plan(player => TransferPlanner.AddWithTags(player, files, targetFolder));

    /// <summary>Queues a tag change for a song, or for every song directly in a folder.</summary>
    /// <param name="node">A song or a folder.</param>
    /// <param name="edit">The change.</param>
    public void EditTags(FolderNode node, TagEdit edit) => Plan(player => TransferPlanner.EditTags(player, node, edit));

    /// <summary>
    /// Reads a song's tags from the player off the UI thread. Never throws: problems come back as a
    /// user-facing text, with details in the log only (A10).
    /// </summary>
    /// <param name="song">The song.</param>
    /// <param name="cancel">Cancelled when another node is selected.</param>
    public async Task<TagReadResult> ReadTagsAsync(FolderNode song, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(song);
        if (_shown is not { } player)
        {
            return new TagReadResult(null, TransferQueue.DeviceFailed);
        }

        try
        {
            SongTags tags = await Task.Run(
                () =>
                {
                    SongTags? read = null;
                    _connection.Use(player.Device.Id, (storage, capability) =>
                    {
                        cancel.ThrowIfCancellationRequested();
                        read = _operations(storage, capability).ReadTags(song.Path);
                    });
                    return read!;
                },
                cancel).ConfigureAwait(true);
            return new TagReadResult(tags, null);
        }
        catch (OperationCanceledException)
        {
            return new TagReadResult(null, null);
        }
        catch (TransferRefusedException ex)
        {
            return new TagReadResult(null, ex.Message);
        }
        catch (DeviceException ex)
        {
            _log.Failure($"Reading the tags of '{song.Path}' failed.", ex);
            return new TagReadResult(null, TransferQueue.DeviceFailed);
        }
#pragma warning disable CA1031 // Top of a background read started by a click: any error is reported, never thrown at the UI.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Failure($"Reading the tags of '{song.Path}' failed unexpectedly.", ex);
            return new TagReadResult(null, TransferQueue.UnexpectedFailure);
        }
    }

    /// <summary>
    /// Prepares "Tidy up" (Q9) for a folder in the Music tab, or the whole tab; null when no player is shown or
    /// the tab has no Music folder. The scan starts when the window calls <see cref="TidyViewModel.ScanAsync"/>.
    /// </summary>
    /// <param name="musicTree">The Music tab's tree.</param>
    /// <param name="scope">The selected folder, or the tab's tree.</param>
    public TidyViewModel? StartTidy(FolderNode musicTree, FolderNode scope)
    {
        if (_shown is not { } player)
        {
            return null;
        }

        return new TidyViewModel(player, musicTree, scope, path => ReadTagsForTidy(player, path), _log);
    }

    /// <summary>Queues the ticked changes of a confirmed tidy-up, then the ticked empty folders.</summary>
    /// <param name="changes">The ticked song changes.</param>
    /// <param name="emptyFolders">The ticked folders to remove, deepest first.</param>
    public void ApplyTidy(IReadOnlyList<SongChange> changes, IReadOnlyList<string> emptyFolders) =>
        Plan(player => TransferPlanner.Tidy(player, changes, emptyFolders));

    /// <summary>Queues copying recordings to a folder on the PC (Q12); the player is only read.</summary>
    /// <param name="node">A recording, a folder in the Recordings tab, or the tab's own folder.</param>
    /// <param name="pcFolder">The folder the user chose on the PC.</param>
    public void Export(NodeViewModel node, string pcFolder)
    {
        ArgumentNullException.ThrowIfNull(node);
        Plan(player => TransferPlanner.Export(player, node.Node, pcFolder));
    }

    /// <summary>Shows a Device page warning's file or folder, selected, in its tab.</summary>
    /// <param name="warning">The warning.</param>
    /// <returns>False if the entry is no longer shown.</returns>
    public bool Reveal(PlayerWarning warning)
    {
        ArgumentNullException.ThrowIfNull(warning);
        for (int i = 0; i < Areas.Count; i++)
        {
            if (Areas[i].Title == warning.AreaTitle && Areas[i].Reveal(warning.Path))
            {
                SelectedTab = i;
                return true;
            }
        }

        return false;
    }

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
        foreach (AreaViewModel old in Areas)
        {
            old.Tags?.Cancel();
        }

        Areas = snapshot.Areas
            .Select(a =>
            {
                AreaKind kind = KindOf(snapshot, a);
                return new AreaViewModel(a, kind, _expanded, selected, TagPanelFor(kind, a));
            })
            .ToList();
        Raise(nameof(Formats));
        Device = new DeviceViewModel(snapshot);
        CanRetry = false;
        CanOpenLog = false;
        IsConnected = true;
    }

    private static AreaKind KindOf(DeviceSnapshot snapshot, ContentArea area) =>
        DevicePath.AreSame(area.Path, snapshot.Capability.MusicRoot) ? AreaKind.Music
            : DevicePath.AreSame(area.Path, ContentArea.AudiobooksPath) ? AreaKind.Audiobooks
            : AreaKind.Recordings;

    // Tags are edited in Music and Audiobooks (Q17, Q20).
    private TagPanelViewModel? TagPanelFor(AreaKind kind, ContentArea area) =>
        area.Tree is not null && kind != AreaKind.Recordings
            ? new TagPanelViewModel(ReadTagsAsync, EditTags)
            : null;

    // One song per use of the connection, so the scan never holds the player for long (Q18).
    private SongTags ReadTagsForTidy(DeviceSnapshot player, string path)
    {
        SongTags? read = null;
        _connection.Use(player.Device.Id, (storage, capability) => read = _operations(storage, capability).ReadTags(path));
        return read!;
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
        foreach (AreaViewModel old in Areas)
        {
            old.Tags?.Cancel();
        }

        _shown = null;
        Title = Product.WindowTitle(null);
        IsConnected = false;
        Areas = [];
        Device = null;
        EmptyTitle = title;
        EmptyMessage = message;
        CanRetry = canRetry;
        CanOpenLog = canRetry;
    }
}
