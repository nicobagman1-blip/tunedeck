using TuneDeck.Core.Browsing;

namespace TuneDeck.App.ViewModels;

/// <summary>A file or folder in a tab's tree, with the expand and select state the tree binds to.</summary>
public sealed class NodeViewModel : ObservableObject
{
    private readonly ISet<string> _expanded;
    private bool _isExpanded;
    private bool _isSelected;

    /// <summary>Creates the node and its children.</summary>
    /// <param name="node">The node from the snapshot.</param>
    /// <param name="expanded">Paths of expanded folders, kept across re-reads of the player.</param>
    /// <param name="parentPath">Path of the folder it is in.</param>
    public NodeViewModel(FolderNode node, ISet<string> expanded, string parentPath)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(expanded);
        Node = node;
        ParentPath = parentPath;
        _expanded = expanded;
        _isExpanded = node.IsFolder && expanded.Contains(node.Path);
        Children = node.Children.Select(c => new NodeViewModel(c, expanded, node.Path)).ToList();
    }

    /// <summary>The node from the snapshot.</summary>
    public FolderNode Node { get; }

    /// <summary>Display name.</summary>
    public string Name => Node.Name;

    /// <summary>Device path.</summary>
    public string Path => Node.Path;

    /// <summary>Folder the node is in.</summary>
    public string ParentPath { get; }

    /// <summary>True for a folder.</summary>
    public bool IsFolder => Node.IsFolder;

    /// <summary>Size in bytes; for a folder, everything below it.</summary>
    public long Size => Node.Size;

    /// <summary>Contents, folders first.</summary>
    public IReadOnlyList<NodeViewModel> Children { get; }

    /// <summary>Only the subfolders, for the folder picker.</summary>
    public IReadOnlyList<NodeViewModel> Folders => Children.Where(c => c.IsFolder).ToList();

    /// <summary>True when the folder is open in the tree.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (Set(ref _isExpanded, value))
            {
                if (value)
                {
                    _expanded.Add(Path);
                }
                else
                {
                    _expanded.Remove(Path);
                }
            }
        }
    }

    /// <summary>True when the node is selected in the tree.</summary>
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    /// <summary>The folder new files go to when this node is selected.</summary>
    public string TargetFolder => IsFolder ? Path : ParentPath;

    /// <summary>Finds a node by path below and including this one, ignoring case.</summary>
    /// <param name="path">Device path.</param>
    public NodeViewModel? Find(string path) =>
        string.Equals(Path, path, StringComparison.OrdinalIgnoreCase)
            ? this
            : Children.Select(c => c.Find(path)).FirstOrDefault(n => n is not null);
}
