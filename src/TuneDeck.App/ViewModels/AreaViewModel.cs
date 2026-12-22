using TuneDeck.Core.Browsing;

namespace TuneDeck.App.ViewModels;

/// <summary>One tab: Music, Audiobooks or Recordings, with its tree and the selected entry.</summary>
public sealed class AreaViewModel : ObservableObject
{
    private NodeViewModel? _selected;

    /// <summary>Creates the tab.</summary>
    /// <param name="area">The area from the snapshot.</param>
    /// <param name="allowsAdding">True if files may be added here (not Recordings).</param>
    /// <param name="expanded">Paths of expanded folders, kept across re-reads.</param>
    /// <param name="selectedPath">Path selected before a re-read, to select again.</param>
    /// <param name="tags">The tag panel, for the Music tab only.</param>
    public AreaViewModel(ContentArea area, bool allowsAdding, ISet<string> expanded, string? selectedPath, TagPanelViewModel? tags = null)
    {
        ArgumentNullException.ThrowIfNull(area);
        Tags = tags;
        Title = area.Title;
        Header = area.Tree is null ? area.Title : $"{area.Title} ({area.Tree.FileCount})";
        RootPath = area.Tree?.Path;
        Root = area.Tree is null ? null : new NodeViewModel(area.Tree, expanded, area.Tree.Path) { IsExpanded = true };
        Items = Root?.Children ?? [];
        CanAdd = allowsAdding && Root is not null;
        EmptyText = area.Tree is null
            ? $"This player has no {area.Path} folder."
            : CanAdd ? "Nothing here yet. Drag songs here from Explorer, or use Add files." : "Nothing here yet.";
        if (selectedPath is not null && Root?.Find(selectedPath) is { } again && again != Root)
        {
            again.IsSelected = true;
            _selected = again;
        }

        _ = Tags?.ShowAsync(_selected?.Node);
    }

    /// <summary>Tab title without the count.</summary>
    public string Title { get; }

    /// <summary>Tab header with the number of files.</summary>
    public string Header { get; }

    /// <summary>The area's folder as the player spells it, or null if it has none.</summary>
    public string? RootPath { get; }

    /// <summary>The area's folder as a node, for the folder picker.</summary>
    public NodeViewModel? Root { get; }

    /// <summary>Top-level contents of the area's folder.</summary>
    public IReadOnlyList<NodeViewModel> Items { get; }

    /// <summary>True when there is nothing to show.</summary>
    public bool IsEmpty => Items.Count == 0;

    /// <summary>True when there is a tree to show.</summary>
    public bool HasItems => !IsEmpty;

    /// <summary>Shown instead of the tree when it is empty.</summary>
    public string EmptyText { get; }

    /// <summary>True if files and folders may be added here.</summary>
    public bool CanAdd { get; }

    /// <summary>The tag panel; null outside the Music tab.</summary>
    public TagPanelViewModel? Tags { get; }

    /// <summary>True when the tab offers tag editing.</summary>
    public bool HasTags => Tags is not null;

    /// <summary>The selected file or folder.</summary>
    public NodeViewModel? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                Raise(nameof(HasSelection));
                Raise(nameof(TargetFolder));
                _ = Tags?.ShowAsync(value?.Node);
            }
        }
    }

    /// <summary>True when something is selected, for Rename, Move and Delete.</summary>
    public bool HasSelection => Selected is not null;

    /// <summary>Where added files and new folders go: the selected folder, the selected file's folder, or the area's folder.</summary>
    public string? TargetFolder => Selected?.TargetFolder ?? RootPath;
}
