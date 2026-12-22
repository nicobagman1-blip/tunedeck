namespace TuneDeck.Core.Browsing;

/// <summary>A file or folder in a browse tree.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Path">Device path.</param>
/// <param name="IsFolder">True for a folder.</param>
/// <param name="Size">Size in bytes; for a folder, the total of everything below it.</param>
/// <param name="Children">Contents of a folder, folders first; empty for files.</param>
/// <param name="ChildrenOmitted">True if the folder lies below the tree depth cap and was not read.</param>
public sealed record FolderNode(
    string Name,
    string Path,
    bool IsFolder,
    long Size,
    IReadOnlyList<FolderNode> Children,
    bool ChildrenOmitted = false)
{
    /// <summary>Number of files at any depth below this node (1 for a file).</summary>
    public int FileCount { get; } = IsFolder ? Children.Sum(c => c.FileCount) : 1;
}
