using System.Globalization;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Browsing;

/// <summary>What is wrong with a file or folder on the player.</summary>
[Flags]
public enum WarningKinds
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The player can't play the file's format.</summary>
    Unplayable = 1,

    /// <summary>The file lies deeper than the player reads.</summary>
    TooDeep = 2,

    /// <summary>A folder too deep for TuneDeck to read; what is in it is not known.</summary>
    NotRead = 4,
}

/// <summary>One row of the Device page's warnings (Q4).</summary>
/// <param name="AreaTitle">The tab the entry is in.</param>
/// <param name="Path">Device path of the file or folder.</param>
/// <param name="IsFolder">True for a folder.</param>
/// <param name="Kinds">What is wrong.</param>
/// <param name="Reason">Why, for the user.</param>
public sealed record PlayerWarning(string AreaTitle, string Path, bool IsFolder, WarningKinds Kinds, string Reason);

/// <summary>
/// Finds files the player can't play and files deeper than it reads (Q4), from the snapshot already read on
/// connect, so the scan costs no extra USB traffic. The depth limit and formats come from the capability file
/// (Q14) and apply to every content folder, as <see cref="TransferRules"/> does.
/// </summary>
public static class PlayerWarnings
{
    /// <summary>Scans every tab of a snapshot; rows in tab order, then by path.</summary>
    /// <param name="snapshot">The connected player.</param>
    public static IReadOnlyList<PlayerWarning> Scan(DeviceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        List<PlayerWarning> warnings = [];
        foreach (ContentArea area in snapshot.Areas)
        {
            if (area.Tree is not { } tree)
            {
                continue;
            }

            int start = warnings.Count;
            int areaLevels = DevicePath.Segments(tree.Path).Count;
            foreach (FolderNode child in tree.Children)
            {
                Walk(snapshot, area.Title, child, areaLevels, warnings);
            }

            warnings.Sort(start, warnings.Count - start, Comparer<PlayerWarning>.Create(
                (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path)));
        }

        return warnings;
    }

    private static void Walk(DeviceSnapshot snapshot, string areaTitle, FolderNode node, int areaLevels, List<PlayerWarning> warnings)
    {
        int maxDepth = snapshot.Capability.MaxDepth;
        if (node.IsFolder)
        {
            if (node.ChildrenOmitted)
            {
                warnings.Add(new PlayerWarning(
                    areaTitle,
                    node.Path,
                    IsFolder: true,
                    WarningKinds.NotRead | WarningKinds.TooDeep,
                    string.Format(
                        CultureInfo.CurrentCulture,
                        "This folder is more than {0} levels deep, so TuneDeck doesn't read what is in it, and the player doesn't either.",
                        DeviceBrowser.MaxTreeDepth)));
                return;
            }

            foreach (FolderNode child in node.Children)
            {
                Walk(snapshot, areaTitle, child, areaLevels, warnings);
            }

            return;
        }

        int level = DevicePath.Segments(node.Path).Count - 1 - areaLevels;
        WarningKinds kinds = WarningKinds.None;
        List<string> reasons = [];
        if (TransferRules.CheckFormat(snapshot.Capability, node.Name) is { } format)
        {
            kinds |= WarningKinds.Unplayable;
            reasons.Add(format);
        }

        if (level > maxDepth)
        {
            kinds |= WarningKinds.TooDeep;
            reasons.Add(string.Format(
                CultureInfo.CurrentCulture,
                "It is {0} folders deep. The player only reads {1} folder levels, so it won't find it.",
                level,
                maxDepth));
        }

        if (kinds != WarningKinds.None)
        {
            warnings.Add(new PlayerWarning(areaTitle, node.Path, IsFolder: false, kinds, string.Join(" ", reasons)));
        }
    }
}
