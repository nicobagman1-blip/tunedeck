using TuneDeck.Core.Browsing;
using TuneDeck.Core.Tags;

namespace TuneDeck.App.ViewModels;

/// <summary>What the tag panel shows.</summary>
public enum TagPanelMode
{
    /// <summary>Nothing selected: a hint.</summary>
    Hint,

    /// <summary>A song's tags are being read.</summary>
    Reading,

    /// <summary>One song's four fields.</summary>
    Song,

    /// <summary>Artist and album for every song directly in a folder.</summary>
    Folder,

    /// <summary>Why the tags can't be shown.</summary>
    Message,
}

/// <summary>The result of reading a song's tags: the tags, or the reason they can't be shown.</summary>
/// <param name="Tags">The tags, or null.</param>
/// <param name="Problem">User-facing reason when <paramref name="Tags"/> is null; null when the read was cancelled.</param>
public sealed record TagReadResult(SongTags? Tags, string? Problem);

/// <summary>
/// The Music tab's tag panel (Q17): the selected song's tags, read when it is selected, or artist and album
/// for every song directly in the selected folder. Saving queues the change; nothing changes until it runs.
/// </summary>
/// <param name="read">Reads a song's tags from the player.</param>
/// <param name="save">Queues a tag change for a song or a folder.</param>
public sealed class TagPanelViewModel(Func<FolderNode, CancellationToken, Task<TagReadResult>> read, Action<FolderNode, TagEdit> save) : ObservableObject
{
    private const string HintText = "Select a song to see and change its tags, or a folder to set the artist and album of the songs in it.";
    private const string QueuedText = "Queued. When the queue is done, the new tags show here.";
    private const string TrackProblem = "Use a number from 1 to 999, or leave it empty.";

    // Arrow keys move the selection quickly; read only once it rests on a song.
    private static readonly TimeSpan ReadDelay = TimeSpan.FromMilliseconds(300);

    private CancellationTokenSource? _pending;
    private FolderNode? _node;
    private SongTags? _loaded;
    private int _folderSongs;
    private TagPanelMode _mode = TagPanelMode.Hint;
    private string _heading = string.Empty;
    private string _message = HintText;
    private string _title = string.Empty;
    private string _artist = string.Empty;
    private string _album = string.Empty;
    private string _trackNumber = string.Empty;

    /// <summary>What the panel shows.</summary>
    public TagPanelMode Mode
    {
        get => _mode;
        private set
        {
            if (Set(ref _mode, value))
            {
                foreach (string name in new[] { nameof(IsReading), nameof(IsSong), nameof(ShowFields), nameof(HasMessage), nameof(CanSave), nameof(SaveText), nameof(Note) })
                {
                    Raise(name);
                }
            }
        }
    }

    /// <summary>True while reading.</summary>
    public bool IsReading => Mode == TagPanelMode.Reading;

    /// <summary>True when one song is shown, so title and track number are offered.</summary>
    public bool IsSong => Mode == TagPanelMode.Song;

    /// <summary>True when fields are offered (a song or a folder).</summary>
    public bool ShowFields => Mode is TagPanelMode.Song or TagPanelMode.Folder;

    /// <summary>True when <see cref="Message"/> is shown.</summary>
    public bool HasMessage => Mode is TagPanelMode.Hint or TagPanelMode.Message;

    /// <summary>The selected song's or folder's name.</summary>
    public string Heading { get => _heading; private set => Set(ref _heading, value); }

    /// <summary>A hint, or why the tags can't be shown.</summary>
    public string Message { get => _message; private set => Set(ref _message, value); }

    /// <summary>Title as edited.</summary>
    public string Title { get => _title; set => SetField(ref _title, value); }

    /// <summary>Artist as edited.</summary>
    public string Artist { get => _artist; set => SetField(ref _artist, value); }

    /// <summary>Album as edited.</summary>
    public string Album { get => _album; set => SetField(ref _album, value); }

    /// <summary>Track number as typed.</summary>
    public string TrackNumber
    {
        get => _trackNumber;
        set
        {
            if (SetField(ref _trackNumber, value))
            {
                Raise(nameof(TrackError));
            }
        }
    }

    /// <summary>Why the track number can't be used, or null.</summary>
    public string? TrackError => TagRules.TryParseTrackNumber(TrackNumber, out _) ? null : TrackProblem;

    /// <summary>Text of the save button.</summary>
    public string SaveText => Mode == TagPanelMode.Folder
        ? _folderSongs == 1 ? "Apply to 1 song" : $"Apply to {_folderSongs} songs"
        : "Save to player";

    /// <summary>How saving works, under the button.</summary>
    public string Note => Mode == TagPanelMode.Folder
        ? "Leave a box empty to keep each song's own value. Title and track number are not changed."
        : "The player can't change a file in place: TuneDeck uploads a new copy and moves the old one to the trash.";

    /// <summary>Number of songs a folder edit changes.</summary>
    public int FolderSongs => _folderSongs;

    /// <summary>True when there is a valid change to save.</summary>
    public bool CanSave => Mode switch
    {
        TagPanelMode.Song => Edited() is { } edited && edited != _loaded,
        TagPanelMode.Folder => !string.IsNullOrWhiteSpace(Artist) || !string.IsNullOrWhiteSpace(Album),
        _ => false,
    };

    /// <summary>Shows a node: reads a song's tags, or offers a folder edit. Never throws.</summary>
    /// <param name="node">The selected node, or null.</param>
    public async Task ShowAsync(FolderNode? node)
    {
        Cancel();
        _node = node;
        _loaded = null;
        Fill(SongTags.Empty);
        Heading = node?.Name ?? string.Empty;
        if (node is null)
        {
            ShowMessage(TagPanelMode.Hint, HintText);
            return;
        }

        if (node.IsFolder)
        {
            _folderSongs = node.Children.Count(c => !c.IsFolder && TagRules.IsEditableFormat(c.Name));
            if (_folderSongs == 0)
            {
                ShowMessage(TagPanelMode.Message, Core.Transfers.TransferPlanner.NoSongsInFolder);
                return;
            }

            Mode = TagPanelMode.Folder;
            Raise(nameof(SaveText));
            Raise(nameof(FolderSongs));
            return;
        }

        if (!TagRules.IsEditableFormat(node.Name))
        {
            ShowMessage(TagPanelMode.Message, TagRules.NotEditable);
            return;
        }

        var pending = new CancellationTokenSource();
        _pending = pending;
        Mode = TagPanelMode.Reading;
        TagReadResult result;
        try
        {
            await Task.Delay(ReadDelay, pending.Token).ConfigureAwait(true);
            result = await read(node, pending.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (pending.IsCancellationRequested || !ReferenceEquals(_node, node))
        {
            return;
        }

        if (result.Tags is { } tags)
        {
            _loaded = tags;
            Fill(tags);
            Mode = TagPanelMode.Song;
        }
        else if (result.Problem is { } problem)
        {
            ShowMessage(TagPanelMode.Message, problem);
        }
    }

    /// <summary>Queues the change shown, if any.</summary>
    public void Save()
    {
        if (!CanSave || _node is null)
        {
            return;
        }

        if (Mode == TagPanelMode.Song && Edited() is { } edited)
        {
            save(_node, new TagEdit(TagFields.All, edited));
        }
        else if (Mode == TagPanelMode.Folder)
        {
            TagFields fields = (string.IsNullOrWhiteSpace(Artist) ? TagFields.None : TagFields.Artist)
                | (string.IsNullOrWhiteSpace(Album) ? TagFields.None : TagFields.Album);
            save(_node, new TagEdit(fields, TagRules.Clean(new SongTags(string.Empty, Artist, Album, null))));
        }

        ShowMessage(TagPanelMode.Message, QueuedText);
    }

    /// <summary>Stops a pending read; called when the panel is replaced.</summary>
    public void Cancel()
    {
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
    }

    // The fields as tags, cleaned; null while the track number is not valid.
    private SongTags? Edited() =>
        TagRules.TryParseTrackNumber(TrackNumber, out int? track)
            ? TagRules.Clean(new SongTags(Title, Artist, Album, track))
            : null;

    private void Fill(SongTags tags)
    {
        Title = tags.Title;
        Artist = tags.Artist;
        Album = tags.Album;
        TrackNumber = tags.TrackNumber?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private void ShowMessage(TagPanelMode mode, string message)
    {
        Message = message;
        Mode = mode;
    }

    private bool SetField(ref string field, string? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (!Set(ref field, value ?? string.Empty, name))
        {
            return false;
        }

        Raise(nameof(CanSave));
        return true;
    }
}
