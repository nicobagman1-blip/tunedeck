using System.IO;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Tags;

namespace TuneDeck.App.ViewModels;

/// <summary>One file in the "Add with tags" list: its tags as read from the PC and as edited.</summary>
public sealed class SongRowViewModel : ObservableObject
{
    private SongTags? _original;
    private bool _isEditable;
    private string _note = "Reading tags…";
    private string _title = string.Empty;
    private string _artist = string.Empty;
    private string _album = string.Empty;
    private string _trackNumber = string.Empty;

    /// <summary>Creates the row; call <see cref="Load"/> off the UI thread to read the tags.</summary>
    /// <param name="path">The file on the PC.</param>
    public SongRowViewModel(string path)
    {
        Path = path;
        FileName = System.IO.Path.GetFileName(path);
    }

    /// <summary>The file on the PC.</summary>
    public string Path { get; }

    /// <summary>The file's name.</summary>
    public string FileName { get; }

    /// <summary>True once the tags were read and may be edited.</summary>
    public bool IsEditable { get => _isEditable; private set => Set(ref _isEditable, value); }

    /// <summary>Why the row can't be edited, or how it is added.</summary>
    public string Note { get => _note; private set => Set(ref _note, value); }

    /// <summary>Title as edited.</summary>
    public string Title { get => _title; set => SetText(ref _title, value); }

    /// <summary>Artist as edited.</summary>
    public string Artist { get => _artist; set => SetText(ref _artist, value); }

    /// <summary>Album as edited.</summary>
    public string Album { get => _album; set => SetText(ref _album, value); }

    /// <summary>Track number as typed.</summary>
    public string TrackNumber { get => _trackNumber; set => SetText(ref _trackNumber, value); }

    /// <summary>True when the track number is empty or from 1 to 999.</summary>
    public bool IsValid => TagRules.TryParseTrackNumber(TrackNumber, out _);

    /// <summary>
    /// Reads the file's tags; the file is opened for reading only. Problems are shown on the row, and the
    /// file is then added as it is. Never throws.
    /// </summary>
    /// <param name="tags">The tag reader.</param>
    /// <param name="log">Where read failures are recorded (file names only, T6).</param>
    /// <returns>The tags read, or null.</returns>
    public SongTags? Load(ITagFiles tags, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(log);
        try
        {
            if (!TagRules.IsEditableFormat(FileName))
            {
                return null;
            }

            if (TagRules.CheckSize(new FileInfo(Path).Length) is not null)
            {
                return null;
            }

            return TagRules.Clean(tags.Read(Path));
        }
        catch (TagException ex)
        {
            log.Failure($"Tags of '{FileName}' could not be read.", ex);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The exception's message holds the full PC path, so only its type is logged (T6).
            log.Failure($"'{FileName}' could not be opened to read its tags ({ex.GetType().Name}).");
            return null;
        }
    }

    /// <summary>Shows what <see cref="Load"/> read; call on the UI thread.</summary>
    /// <param name="tags">The tags, or null if they can't be edited.</param>
    public void Show(SongTags? tags)
    {
        _original = tags;
        if (tags is null)
        {
            Note = TagRules.IsEditableFormat(FileName) ? "Tags can't be read; added as it is." : "Added as it is.";
            return;
        }

        Title = tags.Title;
        Artist = tags.Artist;
        Album = tags.Album;
        TrackNumber = tags.TrackNumber?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        Note = string.Empty;
        IsEditable = true;
    }

    /// <summary>The tag change for this file, or null if there is none (or it can't be edited).</summary>
    public TagEdit? Edit()
    {
        if (!IsEditable || _original is null || !TagRules.TryParseTrackNumber(TrackNumber, out int? track))
        {
            return null;
        }

        SongTags edited = TagRules.Clean(new SongTags(Title, Artist, Album, track));
        return edited == _original ? null : new TagEdit(TagFields.All, edited);
    }

    private void SetText(ref string field, string? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (Set(ref field, value ?? string.Empty, name))
        {
            Raise(nameof(IsValid));
        }
    }
}
