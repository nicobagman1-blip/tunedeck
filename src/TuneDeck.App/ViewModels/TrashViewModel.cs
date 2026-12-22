using System.IO;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Trash;

namespace TuneDeck.App.ViewModels;

/// <summary>The Trash tab: files deleted from the player in the last 30 days.</summary>
/// <param name="store">The trash.</param>
/// <param name="log">Where read failures are recorded.</param>
public sealed class TrashViewModel(TrashStore store, IAppLog log) : ObservableObject
{
    private IReadOnlyList<TrashEntry> _entries = [];

    /// <summary>The entries, newest first.</summary>
    public IReadOnlyList<TrashEntry> Entries
    {
        get => _entries;
        private set
        {
            if (Set(ref _entries, value))
            {
                Raise(nameof(IsEmpty));
                Raise(nameof(HasEntries));
                Raise(nameof(Header));
            }
        }
    }

    /// <summary>Tab header with the number of entries.</summary>
    public string Header => Entries.Count == 0 ? "Trash" : $"Trash ({Entries.Count})";

    /// <summary>True when the trash is empty.</summary>
    public bool IsEmpty => Entries.Count == 0;

    /// <summary>True when there is something to restore.</summary>
    public bool HasEntries => !IsEmpty;

    /// <summary>The trash folder on the PC.</summary>
    public string FolderPath => store.Root;

    /// <summary>How long files are kept, for the explanation above the list.</summary>
    public string Explanation { get; } =
        $"Files deleted from the player are kept on this PC for {TrashStore.RetentionDays} days. Select files and choose Restore to put them back where they were.";

    /// <summary>Reads the trash folder again.</summary>
    public void Reload()
    {
        try
        {
            Entries = store.List();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Failure("Reading the trash failed.", ex);
            Entries = [];
        }
    }
}
