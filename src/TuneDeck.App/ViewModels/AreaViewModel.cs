using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;

namespace TuneDeck.App.ViewModels;

/// <summary>Which content area a tab shows (Q12); decides what the tab offers.</summary>
public enum AreaKind
{
    /// <summary>Songs: add, tags, tidy-up.</summary>
    Music,

    /// <summary>Audiobooks: add and tags.</summary>
    Audiobooks,

    /// <summary>Recordings made on the player: export to the PC and delete; nothing can be added.</summary>
    Recordings,
}

/// <summary>One tab: Music, Audiobooks or Recordings, with its tree and the selected entry.</summary>
public sealed class AreaViewModel : ObservableObject
{
    private NodeViewModel? _selected;

    /// <summary>Creates the tab.</summary>
    /// <param name="area">The area from the snapshot.</param>
    /// <param name="kind">Which area it is.</param>
    /// <param name="expanded">Paths of expanded folders, kept across re-reads.</param>
    /// <param name="selectedPath">Path selected before a re-read, to select again.</param>
    /// <param name="tags">The tag panel, for Music and Audiobooks.</param>
    public AreaViewModel(ContentArea area, AreaKind kind, ISet<string> expanded, string? selectedPath, TagPanelViewModel? tags = null)
    {
        ArgumentNullException.ThrowIfNull(area);
        Kind = kind;
        Tags = tags;
        Title = area.Title;
        Header = area.Tree is null ? area.Title : $"{area.Title} ({area.Tree.FileCount})";
        RootPath = area.Tree?.Path;
        Root = area.Tree is null ? null : new NodeViewModel(area.Tree, expanded, area.Tree.Path) { IsExpanded = true };
        Items = Root?.Children ?? [];
        AllowsAdding = kind != AreaKind.Recordings;
        CanAdd = AllowsAdding && Root is not null;
        EmptyText = area.Tree is null
            ? $"This player has no {area.Path} folder."
            : CanAdd ? "Nothing here yet. Drag files here from Explorer, or use Add files." : "No recordings yet. Recordings made on the player show here.";
        if (selectedPath is not null && Root?.Find(selectedPath) is { } again && again != Root)
        {
            again.IsSelected = true;
            _selected = again;
        }

        _ = Tags?.ShowAsync(_selected?.Node);
    }

    /// <summary>Which area the tab shows.</summary>
    public AreaKind Kind { get; }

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

    /// <summary>True if the tab offers adding at all (not Recordings), so the add buttons show.</summary>
    public bool AllowsAdding { get; }

    /// <summary>True if files and folders may be added here now.</summary>
    public bool CanAdd { get; }

    /// <summary>True when the tab offers "Tidy up" (Music only, Q9).</summary>
    public bool OffersTidy => Kind == AreaKind.Music;

    /// <summary>True when the tab offers "Export to PC" (Recordings only, Q12).</summary>
    public bool OffersExport => Kind == AreaKind.Recordings;

    /// <summary>What "Export to PC" copies: the selected recording or folder, or the whole tab.</summary>
    public NodeViewModel? ExportScope => Selected ?? Root;

    /// <summary>The tag panel; null in Recordings.</summary>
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
                Raise(nameof(ExportScope));
                _ = Tags?.ShowAsync(value?.Node);
            }
        }
    }

    /// <summary>True when something is selected, for Rename, Move and Delete.</summary>
    public bool HasSelection => Selected is not null;

    /// <summary>Where added files and new folders go: the selected folder, the selected file's folder, or the area's folder.</summary>
    public string? TargetFolder => Selected?.TargetFolder ?? RootPath;

    /// <summary>Opens the folders down to a file or folder and selects it, as for a Device page warning.</summary>
    /// <param name="path">Device path inside the tab.</param>
    /// <returns>False if the tab has no such entry.</returns>
    public bool Reveal(string path)
    {
        NodeViewModel? current = Root;
        while (current is not null && !DevicePath.AreSame(current.Path, path))
        {
            current.IsExpanded = true;
            current = current.Children.FirstOrDefault(c => DevicePath.IsSameOrInside(path, c.Path));
        }

        if (current is null || current == Root)
        {
            return false;
        }

        if (Selected is { } old && old != current)
        {
            old.IsSelected = false;
        }

        current.IsSelected = true;
        Selected = current;
        return true;
    }
}
