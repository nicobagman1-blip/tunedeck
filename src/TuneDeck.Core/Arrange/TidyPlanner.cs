using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Arrange;

/// <summary>A planned tidy-up: the changes to preview, the songs left as they are, and which folders it empties.</summary>
public sealed class TidyPlan
{
    private readonly FolderNode _tree;

    internal TidyPlan(FolderNode tree, IReadOnlyList<SongChange> changes, IReadOnlyList<SongLeft> left, int alreadyTidy)
    {
        _tree = tree;
        Changes = changes;
        Left = left;
        AlreadyTidy = alreadyTidy;
    }

    /// <summary>The changes, in path order.</summary>
    public IReadOnlyList<SongChange> Changes { get; }

    /// <summary>Songs that stay as they are, with the reason.</summary>
    public IReadOnlyList<SongLeft> Left { get; }

    /// <summary>Songs that need no change.</summary>
    public int AlreadyTidy { get; }

    /// <summary>
    /// Folders left without any file once <paramref name="chosen"/> are done, deepest first, so they can be
    /// removed in order. Folders that were empty before are not included: the tidy-up did not empty them.
    /// </summary>
    /// <param name="chosen">The changes the user kept ticked.</param>
    public IReadOnlyList<string> EmptiedFolders(IEnumerable<SongChange> chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = new List<FolderNode>();
        Walk(_tree, isRoot: true);
        foreach (SongChange change in chosen)
        {
            files.Remove(DevicePath.Normalize(change.Path));
            files.Add(DevicePath.Normalize(change.NewPath));
        }

        // Every folder that still holds a file, at any depth: one walk up from each file (runs on every untick).
        var holding = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            string folder = DevicePath.Parent(file);
            while (holding.Add(folder) && folder != DevicePath.Root)
            {
                folder = DevicePath.Parent(folder);
            }
        }

        return folders
            .Select(f => DevicePath.Normalize(f.Path))
            .Where(path => !holding.Contains(path))
            .OrderByDescending(p => DevicePath.Segments(p).Count)
            .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        void Walk(FolderNode node, bool isRoot)
        {
            if (!node.IsFolder)
            {
                files.Add(DevicePath.Normalize(node.Path));
                return;
            }

            if (!isRoot && !node.ChildrenOmitted && node.FileCount > 0)
            {
                folders.Add(node);
            }

            foreach (FolderNode child in node.Children)
            {
                Walk(child, isRoot: false);
            }
        }
    }
}

/// <summary>
/// Plans a tidy-up of songs in the Music tab (Q9): clean-up of names and tags, and the
/// <c>Artist\Album\NN - Title.ext</c> layout. Nothing is ever overwritten: a name already taken on the player,
/// or by another song in the plan, gets a number; the song's current name always counts as taken, so no change
/// depends on another one happening first.
/// </summary>
public static class TidyPlanner
{
    /// <summary>Reason a song without an artist stays put when clean-up is on.</summary>
    public const string NoArtist = "No artist tag, and the file name doesn't say who it's by (\"Artist - Title\").";

    /// <summary>Reason a song without an artist stays put when clean-up is off.</summary>
    public const string NoArtistTag = "No artist tag. Tick \"Clean up\" to fill it from the file name.";

    /// <summary>Reason a song without a title stays put.</summary>
    public const string NoTitle = "No title tag, and the file name gives none.";

    /// <summary>Reason a song without a title stays put when clean-up is off.</summary>
    public const string NoTitleTag = "No title tag. Tick \"Clean up\" to fill it from the file name.";

    /// <summary>Reason when artist, album or title has nothing a file name can hold.</summary>
    public const string NoUsableName = "Its artist, album or title has no characters a file name can use.";

    /// <summary>Reason when every numbered name is taken.</summary>
    public const string NoFreeName = "Every name for it in that folder is taken.";

    /// <summary>Reason when a file has the name of a folder the song would go in.</summary>
    public const string FileInTheWay = "A file has the name of a folder it would go in.";

    /// <summary>Highest number tried for a name that is taken.</summary>
    public const int MaxNumber = 99;

    /// <summary>
    /// The one gate for a tidy-up change, used when planning, queueing and applying it: the song is one whose
    /// tags TuneDeck edits, and its new place is a valid name inside the Music tab within the depth limit.
    /// </summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="change">The change.</param>
    /// <returns>Null if allowed, else the reason.</returns>
    public static string? CheckChange(DeviceCapability capability, SongChange change)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(change);
        if (TagRules.CheckOnPlayer(capability, change.Path) is { } problem)
        {
            return problem;
        }

        if (!DevicePath.IsSafePath(change.NewPath) || !DevicePath.IsSameOrInside(DevicePath.Parent(change.NewPath), capability.MusicRoot))
        {
            return TagRules.NotEditable;
        }

        return TransferRules.CheckAdd(capability, DevicePath.Name(change.NewPath), DevicePath.Parent(change.NewPath));
    }

    /// <summary>The files a tidy-up of <paramref name="scope"/> looks at: every file in it, at any depth, in path order.</summary>
    /// <param name="scope">The Music tab's tree or a folder in it.</param>
    public static IReadOnlyList<FolderNode> FilesIn(FolderNode scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var files = new List<FolderNode>();
        Collect(scope);
        return files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList();

        void Collect(FolderNode node)
        {
            if (!node.IsFolder)
            {
                files.Add(node);
                return;
            }

            foreach (FolderNode child in node.Children)
            {
                Collect(child);
            }
        }
    }

    /// <summary>Plans the tidy-up. Reads nothing from the player: <paramref name="songs"/> holds what the scan found.</summary>
    /// <param name="capability">The player's capability (music folder, formats, depth limit).</param>
    /// <param name="musicTree">The whole Music tab, to see which names are taken.</param>
    /// <param name="songs">The scanned songs.</param>
    /// <param name="options">What to do.</param>
    public static TidyPlan Plan(DeviceCapability capability, FolderNode musicTree, IReadOnlyList<ScannedSong> songs, TidyOptions options)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(musicTree);
        ArgumentNullException.ThrowIfNull(songs);
        var names = new TakenNames(musicTree);
        var changes = new List<SongChange>();
        var left = new List<SongLeft>();
        int alreadyTidy = 0;
        foreach (ScannedSong song in songs.OrderBy(s => s.Path, StringComparer.OrdinalIgnoreCase))
        {
            string? problem = Check(capability, song);
            if (problem is not null || song.Tags is not { } oldTags)
            {
                left.Add(new SongLeft(song.Path, problem ?? song.Problem ?? TagRules.Unreadable));
                continue;
            }

            SongTags newTags = options.HasFlag(TidyOptions.CleanUp) ? CleanTags(song.Path, oldTags) : oldTags;
            (string? folder, string? name, string? reason) = Target(capability, song.Path, newTags, options);
            if (reason is not null)
            {
                left.Add(new SongLeft(song.Path, reason));
                continue;
            }

            if (TransferRules.CheckAdd(capability, name!, folder!) is { } rule)
            {
                left.Add(new SongLeft(song.Path, rule));
                continue;
            }

            if ((folder = names.ResolveFolder(folder!)) is null)
            {
                left.Add(new SongLeft(song.Path, FileInTheWay));
                continue;
            }

            (string? newPath, bool numbered) = names.Claim(song.Path, folder, name!);
            if (newPath is null)
            {
                left.Add(new SongLeft(song.Path, NoFreeName));
                continue;
            }

            if (string.Equals(newPath, DevicePath.Normalize(song.Path), StringComparison.Ordinal) && newTags == oldTags)
            {
                alreadyTidy++;
                continue;
            }

            changes.Add(new SongChange(song.Path, newPath, oldTags, newTags, numbered));
        }

        return new TidyPlan(musicTree, changes, left, alreadyTidy);
    }

    private static string? Check(DeviceCapability capability, ScannedSong song) =>
        song.Tags is null
            ? song.Problem ?? TagRules.Unreadable
            : TagRules.CheckOnPlayer(capability, song.Path) ?? TagRules.CheckSize(song.Size);

    // Clean-up (Q9): noise goes from the title; empty title, artist and track are filled from the file name.
    private static SongTags CleanTags(string path, SongTags tags)
    {
        NameParts parts = SongNames.Parse(DevicePath.Name(path));
        return TagRules.Clean(new SongTags(
            tags.Title.Length == 0 ? parts.Title : SongNames.StripNoise(tags.Title),
            tags.Artist.Length == 0 ? parts.Artist : tags.Artist,
            tags.Album,
            tags.TrackNumber ?? parts.TrackNumber));
    }

    private static (string? Folder, string? Name, string? Reason) Target(DeviceCapability capability, string path, SongTags tags, TidyOptions options)
    {
        string name = DevicePath.Name(path);
        string extension = Path.GetExtension(name);
        if (!options.HasFlag(TidyOptions.Arrange))
        {
            return (DevicePath.Parent(path), options.HasFlag(TidyOptions.CleanUp) ? CleanName(name) : name, null);
        }

        bool cleanUp = options.HasFlag(TidyOptions.CleanUp);
        if (tags.Artist.Length == 0)
        {
            return (null, null, cleanUp ? NoArtist : NoArtistTag);
        }

        if (tags.Title.Length == 0)
        {
            return (null, null, cleanUp ? NoTitle : NoTitleTag);
        }

        string artist = SongNames.SafeSegment(tags.Artist, SongNames.MaxFolderNameLength);
        string album = SongNames.SafeSegment(tags.Album.Length == 0 ? SongNames.SinglesFolder : tags.Album, SongNames.MaxFolderNameLength);
        string fileName = SongNames.FileName(tags.TrackNumber, tags.Title, extension);
        if (artist.Length == 0 || album.Length == 0 || fileName.Length == 0)
        {
            return (null, null, NoUsableName);
        }

        return (DevicePath.Combine(DevicePath.Combine(DevicePath.Normalize(capability.MusicRoot), artist), album), fileName, null);
    }

    // The name without noise; unchanged when there is none, so clean-up never renames a song only to tidy its characters.
    private static string CleanName(string name)
    {
        string stem = Path.GetFileNameWithoutExtension(name);
        string extension = Path.GetExtension(name);
        string stripped = SongNames.StripNoise(stem);
        if (stripped == TagRules.CleanText(stem))
        {
            return name;
        }

        string safe = SongNames.SafeSegment(stripped, SongNames.MaxFileNameLength - extension.Length);
        return safe.Length == 0 ? name : safe + extension;
    }

    // Names on the player plus names given out by this plan; folders keep the spelling they already have.
    private sealed class TakenNames
    {
        private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _folders = new(StringComparer.OrdinalIgnoreCase);

        public TakenNames(FolderNode tree) => Add(tree);

        // The folder as the player spells it, with planned folders spelled as first planned; null if a file is in the way.
        public string? ResolveFolder(string folder)
        {
            string current = DevicePath.Root;
            foreach (string segment in DevicePath.Segments(folder))
            {
                string next = DevicePath.Combine(current, segment);
                if (_files.Contains(next))
                {
                    return null;
                }

                if (!_folders.TryGetValue(next, out string? spelled))
                {
                    spelled = next;
                    _folders[next] = spelled;
                }

                current = spelled;
            }

            return current;
        }

        public (string? Path, bool Numbered) Claim(string songPath, string folder, string name)
        {
            string own = DevicePath.Normalize(songPath);
            for (int number = 1; number <= MaxNumber; number++)
            {
                string candidate = DevicePath.Combine(folder, number == 1 ? name : SongNames.Numbered(name, number));
                bool isOwn = string.Equals(candidate, own, StringComparison.OrdinalIgnoreCase);
                if (isOwn || (!_files.Contains(candidate) && !_folders.ContainsKey(candidate)))
                {
                    _files.Add(candidate);
                    return (candidate, number > 1);
                }
            }

            return (null, false);
        }

        private void Add(FolderNode node)
        {
            string path = DevicePath.Normalize(node.Path);
            if (!node.IsFolder)
            {
                _files.Add(path);
                return;
            }

            _folders[path] = path;
            foreach (FolderNode child in node.Children)
            {
                Add(child);
            }
        }
    }
}
