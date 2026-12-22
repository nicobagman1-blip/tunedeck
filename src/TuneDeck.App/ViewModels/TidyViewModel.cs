using TuneDeck.Core;
using TuneDeck.Core.Arrange;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;

namespace TuneDeck.App.ViewModels;

/// <summary>
/// "Tidy up" (Q9, Q18): scans the songs' tags off the UI thread, then shows the preview. Nothing is written to
/// the player here; the window hands the ticked changes to the queue only after the user confirms.
/// </summary>
public sealed class TidyViewModel : ObservableObject, IDisposable
{
    private readonly DeviceSnapshot _player;
    private readonly FolderNode _musicTree;
    private readonly Func<string, SongTags> _readTags;
    private readonly IAppLog _log;
    private readonly IReadOnlyList<FolderNode> _files;
    private readonly CancellationTokenSource _cancel = new();
    private bool _isScanning;
    private int _done;
    private string _status = string.Empty;
    private TidyPreview? _preview;
    private bool _cleanUp = true;
    private bool _arrange = true;
    private bool _disposed;

    /// <summary>Creates the view model; call <see cref="ScanAsync"/> to start.</summary>
    /// <param name="player">The connected player.</param>
    /// <param name="musicTree">The whole Music tab.</param>
    /// <param name="scope">The Music tab or a folder in it: the songs to tidy.</param>
    /// <param name="readTags">Reads one song's tags from the player; may throw <see cref="TransferRefusedException"/> or <see cref="DeviceException"/>.</param>
    /// <param name="log">Where failures are recorded.</param>
    public TidyViewModel(DeviceSnapshot player, FolderNode musicTree, FolderNode scope, Func<string, SongTags> readTags, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(musicTree);
        ArgumentNullException.ThrowIfNull(scope);
        _player = player;
        _musicTree = musicTree;
        _readTags = readTags;
        _log = log;
        _files = TidyPlanner.FilesIn(scope);
        ScopeText = DevicePath.AreSame(scope.Path, musicTree.Path) ? "the whole Music tab" : scope.Path;
    }

    /// <summary>What is being tidied, for the window's text.</summary>
    public string ScopeText { get; }

    /// <summary>Number of files to scan.</summary>
    public int Total => _files.Count;

    /// <summary>Files scanned so far.</summary>
    public int Done { get => _done; private set => Set(ref _done, value); }

    /// <summary>True while tags are being read.</summary>
    public bool IsScanning { get => _isScanning; private set => Set(ref _isScanning, value); }

    /// <summary>What the scan is doing, or why it stopped.</summary>
    public string Status { get => _status; private set => Set(ref _status, value); }

    /// <summary>The preview, once the scan is done.</summary>
    public TidyPreview? Preview
    {
        get => _preview;
        private set
        {
            if (Set(ref _preview, value))
            {
                Raise(nameof(HasPreview));
                Raise(nameof(ShowScan));
            }
        }
    }

    /// <summary>True when the preview is shown.</summary>
    public bool HasPreview => Preview is not null;

    /// <summary>True while the scan, or why it stopped, is shown instead of the preview.</summary>
    public bool ShowScan => Preview is null;

    /// <summary>Clean up names and fill empty tags.</summary>
    public bool CleanUp
    {
        get => _cleanUp;
        set
        {
            if (Set(ref _cleanUp, value))
            {
                UpdateOptions();
            }
        }
    }

    /// <summary>Arrange into Artist\Album folders.</summary>
    public bool Arrange
    {
        get => _arrange;
        set
        {
            if (Set(ref _arrange, value))
            {
                UpdateOptions();
            }
        }
    }

    /// <summary>Reads every song's tags, then plans. Never throws: problems end up in <see cref="Status"/>, details in the log (A10).</summary>
    public async Task ScanAsync()
    {
        IsScanning = true;
        Status = $"Reading the tags of {Counted.Of(Total, "file")} from the player…";
        var progress = new Progress<int>(n => Done = n);
        CancellationToken token = _cancel.Token;
        try
        {
            IReadOnlyList<ScannedSong> songs = await Task.Run(() => TidyScan.Read(_files, _readTags, progress, token), token).ConfigureAwait(true);
            Preview = new TidyPreview(_player.Capability, _musicTree, songs, Options());
            Status = string.Empty;
        }
        catch (OperationCanceledException)
        {
            Status = "Stopped. Nothing was changed.";
        }
        catch (DeviceException ex)
        {
            _log.Failure("Reading tags for a tidy-up failed.", ex);
            Status = TransferQueue.DeviceFailed + " Nothing was changed.";
        }
#pragma warning disable CA1031 // Top of a background scan started by a click: any error is reported, never thrown at the UI.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Failure("Reading tags for a tidy-up failed unexpectedly.", ex);
            Status = TransferQueue.UnexpectedFailure;
        }
        finally
        {
            IsScanning = false;
        }
    }

    /// <summary>Stops the scan after the current song.</summary>
    public void Cancel()
    {
        if (!_disposed)
        {
            _cancel.Cancel();
        }
    }

    /// <summary>Stops a running scan and frees its resources.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _cancel.Cancel();
        _cancel.Dispose();
        _disposed = true;
    }

    private TidyOptions Options() =>
        (CleanUp ? TidyOptions.CleanUp : TidyOptions.None) | (Arrange ? TidyOptions.Arrange : TidyOptions.None);

    private void UpdateOptions()
    {
        if (Preview is not null)
        {
            Preview.Options = Options();
        }
    }
}
