using System.ComponentModel;
using System.Globalization;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;

namespace TuneDeck.Core.Arrange;

/// <summary>A tick box in the preview.</summary>
public abstract class TidyChoice : INotifyPropertyChanged
{
    private bool _isChosen = true;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>True if it will be applied.</summary>
    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (_isChosen == value)
            {
                return;
            }

            _isChosen = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChosen)));
        }
    }
}

/// <summary>One song's change in the preview: old → new, its tag changes, and a tick box.</summary>
public sealed class TidyPreviewRow : TidyChoice
{
    /// <summary>Note for a song whose plain name was taken.</summary>
    public const string NumberedNote = "Name taken, so it gets a number";

    internal TidyPreviewRow(SongChange change) => Change = change;

    /// <summary>The change.</summary>
    public SongChange Change { get; }

    /// <summary>Where the song is now.</summary>
    public string OldPath => Change.Path;

    /// <summary>Where it will be.</summary>
    public string NewPath => Change.NewPath;

    /// <summary>The new values of the tags that change, such as "Title: Perfect · Artist: Ed Sheeran"; empty if none.</summary>
    public string TagChanges
    {
        get
        {
            List<string> parts = [];
            SongTags o = Change.OldTags;
            SongTags n = Change.NewTags;
            Add("Title", o.Title, n.Title);
            Add("Artist", o.Artist, n.Artist);
            Add("Album", o.Album, n.Album);
            Add("Track", o.TrackNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, n.TrackNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
            return string.Join(" · ", parts);

            void Add(string label, string before, string after)
            {
                if (before != after)
                {
                    parts.Add($"{label}: {(after.Length == 0 ? "(empty)" : after)}");
                }
            }
        }
    }

    /// <summary>Why the new name has a number; empty otherwise.</summary>
    public string Note => Change.Numbered ? NumberedNote : string.Empty;
}

/// <summary>A folder the tidy-up empties, offered for removal.</summary>
public sealed class TidyFolderRow : TidyChoice
{
    internal TidyFolderRow(string path) => Path = path;

    /// <summary>The folder.</summary>
    public string Path { get; }
}

/// <summary>
/// The preview of a tidy-up (Q9): every change and every emptied folder starts ticked; nothing is applied
/// but what stays ticked. Unticking a song recomputes which folders end up empty. Changing the options plans
/// again from the same scan, without reading the player.
/// </summary>
public sealed class TidyPreview : INotifyPropertyChanged
{
    private readonly DeviceCapability _capability;
    private readonly FolderNode _tree;
    private readonly IReadOnlyList<ScannedSong> _songs;
    private readonly HashSet<string> _unchosenFolders = new(StringComparer.OrdinalIgnoreCase);
    private TidyOptions _options;
    private TidyPlan _plan = null!;
    private List<TidyPreviewRow> _rows = [];
    private List<TidyFolderRow> _folders = [];
    private bool _bulk;

    /// <summary>Plans the tidy-up and ticks everything.</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="musicTree">The whole Music tab.</param>
    /// <param name="songs">What the scan found.</param>
    /// <param name="options">What to do at first.</param>
    public TidyPreview(DeviceCapability capability, FolderNode musicTree, IReadOnlyList<ScannedSong> songs, TidyOptions options)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(musicTree);
        ArgumentNullException.ThrowIfNull(songs);
        _capability = capability;
        _tree = musicTree;
        _songs = songs;
        _options = options;
        Replan();
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>What the tidy-up does; setting it plans again and ticks everything.</summary>
    public TidyOptions Options
    {
        get => _options;
        set
        {
            if (_options == value)
            {
                return;
            }

            _options = value;
            Replan();
            Raise(nameof(Options));
        }
    }

    /// <summary>The changes, one row each.</summary>
    public IReadOnlyList<TidyPreviewRow> Rows => _rows;

    /// <summary>Songs that stay as they are, with the reason.</summary>
    public IReadOnlyList<SongLeft> Left => _plan.Left;

    /// <summary>Folders left empty by the ticked changes, deepest first.</summary>
    public IReadOnlyList<TidyFolderRow> Folders => _folders;

    /// <summary>The ticked changes.</summary>
    public IReadOnlyList<SongChange> ChosenChanges => _rows.Where(r => r.IsChosen).Select(r => r.Change).ToList();

    /// <summary>The ticked folders, deepest first.</summary>
    public IReadOnlyList<string> ChosenFolders => _folders.Where(f => f.IsChosen).Select(f => f.Path).ToList();

    /// <summary>True if anything is ticked.</summary>
    public bool HasChosen => _rows.Any(r => r.IsChosen) || _folders.Any(f => f.IsChosen);

    /// <summary>One line on what is ticked, left and already tidy.</summary>
    public string Summary =>
        string.Create(CultureInfo.InvariantCulture, $"{_rows.Count(r => r.IsChosen)} of {_rows.Count} change(s) ticked, ")
        + string.Create(CultureInfo.InvariantCulture, $"{_folders.Count(f => f.IsChosen)} empty folder(s) to remove, ")
        + string.Create(CultureInfo.InvariantCulture, $"{_plan.Left.Count} song(s) left as they are, {_plan.AlreadyTidy} already tidy.");

    /// <summary>Ticks or unticks every change.</summary>
    /// <param name="chosen">True to tick.</param>
    public void ChooseAll(bool chosen)
    {
        _bulk = true;
        try
        {
            foreach (TidyPreviewRow row in _rows)
            {
                row.IsChosen = chosen;
            }
        }
        finally
        {
            _bulk = false;
        }

        UpdateFolders();
    }

    private void Replan()
    {
        foreach (TidyPreviewRow row in _rows)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        _unchosenFolders.Clear();
        _plan = TidyPlanner.Plan(_capability, _tree, _songs, _options);
        _rows = _plan.Changes.Select(c => new TidyPreviewRow(c)).ToList();
        foreach (TidyPreviewRow row in _rows)
        {
            row.PropertyChanged += OnRowChanged;
        }

        Raise(nameof(Rows));
        Raise(nameof(Left));
        UpdateFolders();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_bulk)
        {
            UpdateFolders();
        }
    }

    // Rebuilt from the ticked songs; a folder the user unticked stays unticked while it is listed.
    private void UpdateFolders()
    {
        foreach (TidyFolderRow old in _folders)
        {
            old.PropertyChanged -= OnFolderChanged;
        }

        _folders = _plan.EmptiedFolders(ChosenChanges)
            .Select(path => new TidyFolderRow(path) { IsChosen = !_unchosenFolders.Contains(path) })
            .ToList();
        foreach (TidyFolderRow folder in _folders)
        {
            folder.PropertyChanged += OnFolderChanged;
        }

        Raise(nameof(Folders));
        RaiseCounts();
    }

    private void OnFolderChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is TidyFolderRow folder)
        {
            if (folder.IsChosen)
            {
                _unchosenFolders.Remove(folder.Path);
            }
            else
            {
                _unchosenFolders.Add(DevicePath.Normalize(folder.Path));
            }
        }

        RaiseCounts();
    }

    private void RaiseCounts()
    {
        Raise(nameof(HasChosen));
        Raise(nameof(Summary));
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
