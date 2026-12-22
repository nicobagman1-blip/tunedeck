using TuneDeck.Core.Browsing;

namespace TuneDeck.App.ViewModels;

/// <summary>One read-only tab: Music, Audiobooks or Recordings.</summary>
/// <param name="area">The area from the snapshot.</param>
public sealed class AreaViewModel(ContentArea area)
{
    /// <summary>Tab header with the number of files.</summary>
    public string Header { get; } = area.Tree is null ? area.Title : $"{area.Title} ({area.Tree.FileCount})";

    /// <summary>Top-level contents of the area's folder.</summary>
    public IReadOnlyList<FolderNode> Items { get; } = area.Tree?.Children ?? [];

    /// <summary>True when there is nothing to show.</summary>
    public bool IsEmpty => Items.Count == 0;

    /// <summary>True when there is a tree to show.</summary>
    public bool HasItems => !IsEmpty;

    /// <summary>Shown instead of the tree when it is empty.</summary>
    public string EmptyText { get; } = area.Tree is null
        ? $"This player has no {area.Path} folder."
        : "Nothing here yet.";
}
