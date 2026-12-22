using TuneDeck.Core.Arrange;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Player.Tests;

/// <summary>
/// Checks against the real Walkman that used to be done by hand (Q19). They skip unless
/// TUNEDECK_PLAYER_TESTS=1 and a Sony player is plugged in, so CI and ordinary builds never touch a device.
/// One class, so its tests run one at a time.
/// </summary>
public sealed class PlayerTests : IDisposable
{
    private readonly PlayerSession? _session = PlayerSession.Enabled ? PlayerSession.TryOpen() : null;

    public void Dispose() => _session?.Dispose();

    private PlayerSession Player
    {
        get
        {
            Assert.SkipUnless(PlayerSession.Enabled, $"Set {PlayerSession.OptIn}=1, with the Walkman plugged in and TuneDeck closed, to run.");
            Assert.SkipWhen(_session is null, "No Sony player is plugged in.");
            return _session!;
        }
    }

    [Fact]
    public void Connect_ReadsTheCapabilityFile()
    {
        DeviceCapability capability = Player.Snapshot.Capability;

        Assert.Equal(CapabilitySource.CapabilityFile, capability.Source);
        Assert.Equal("\\MUSIC\\", capability.MusicRoot);
        Assert.Contains("mp3", capability.Formats);
        Assert.InRange(capability.MaxDepth, 1, 8);
        Assert.DoesNotContain(Player.MusicFiles(), f => f.Path.Contains(PartialFiles.Prefix, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AddedSong_KeepsItsSizeAndTags()
    {
        var tags = new SongTags("Added title", Player.Artist, "Added album", 4);
        string local = Player.PcSong("Added.mp3", tags);

        await Player.AddToInput(local);

        string path = Player.InputFolder + "\\Added.mp3";
        Assert.Equal(new FileInfo(local).Length, Player.SizeOf(path));
        Assert.Equal(tags, Player.ReadTags(path));
    }

    [Fact]
    public async Task EditTags_WritesANewCopy_AndKeepsTheSongPlayable()
    {
        await Player.AddToInput(Player.PcSong("Edit me.mp3", new SongTags("Before", Player.Artist, string.Empty, null)));
        string path = Player.InputFolder + "\\Edit me.mp3";
        FolderNode song = Find(Player.MusicTree(), path);
        var after = new SongTags("After", Player.Artist, "New album", 7);

        PlayerSession.AssertDone(await Player.Run(TransferPlanner.EditTags(Player.Snapshot, song, new TagEdit(TagFields.All, after))));

        Assert.Equal(after, Player.ReadTags(path));
        Assert.Single(Player.MusicFiles(), f => f.Path.StartsWith(Player.InputFolder + "\\", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TidyUp_ArrangesAndTagsSongs_ThenRemovesTheEmptiedFolder()
    {
        string first = Player.PcSong($"{Player.Artist} - First Song (Official Video).mp3");
        string second = Player.PcSong($"{Player.Artist} - Second Song [Lyrics].mp3", new SongTags(string.Empty, string.Empty, "TD Album", 2));
        await Player.AddToInput(first, second);

        TidyPlan plan = Plan();
        IReadOnlyList<string> folders = plan.EmptiedFolders(plan.Changes);
        Assert.Equal(2, plan.Changes.Count);
        Assert.Contains(folders, f => DevicePath.AreSame(f, Player.InputFolder));

        PlayerSession.AssertDone(await Player.Run(TransferPlanner.Tidy(Player.Snapshot, plan.Changes, folders)));

        Assert.Equal(
            new SongTags("First Song", Player.Artist, string.Empty, null),
            Player.ReadTags($"{Player.ArtistFolder}\\{SongNames.SinglesFolder}\\First Song.mp3"));
        Assert.Equal(
            new SongTags("Second Song", Player.Artist, "TD Album", 2),
            Player.ReadTags($"{Player.ArtistFolder}\\TD Album\\02 - Second Song.mp3"));
        Assert.False(Player.Exists(Player.InputFolder));
        Assert.DoesNotContain(Player.MusicFiles(), f => f.Path.Contains(PartialFiles.Prefix, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TidyUp_NeverOverwritesATakenName()
    {
        string singles = $"{Player.ArtistFolder}\\{SongNames.SinglesFolder}";
        await Player.Run([TransferPlanner.NewFolder(Player.Snapshot, Player.Snapshot.Capability.MusicRoot, Player.Artist)]);
        await Player.Run([TransferPlanner.NewFolder(Player.Snapshot, Player.ArtistFolder, SongNames.SinglesFolder)]);
        var keep = new SongTags("Clash Song", Player.Artist, string.Empty, 1);
        PlayerSession.AssertDone(await Player.Run(TransferPlanner.Add(Player.Snapshot, [Player.PcSong("Clash Song.mp3", keep)], singles)));
        long? keptSize = Player.SizeOf(singles + "\\Clash Song.mp3");
        await Player.AddToInput(Player.PcSong($"{Player.Artist} - Clash Song (Official Audio).mp3"));

        TidyPlan plan = Plan();
        SongChange change = Assert.Single(plan.Changes);
        Assert.True(change.Numbered);
        PlayerSession.AssertDone(await Player.Run(TransferPlanner.Tidy(Player.Snapshot, plan.Changes, [])));

        Assert.Equal(keptSize, Player.SizeOf(singles + "\\Clash Song.mp3"));
        Assert.Equal(keep, Player.ReadTags(singles + "\\Clash Song.mp3"));
        Assert.Equal(singles + "\\Clash Song (2).mp3", change.NewPath);
        Assert.NotNull(Player.SizeOf(change.NewPath));
    }

    [Fact]
    public async Task StoppingPartWay_LeavesEverySongWholeAndInOnePlace()
    {
        string[] songs = [.. Enumerable.Range(1, 3).Select(i => Player.PcSong($"{Player.Artist} - Song {i} (Official Video).mp3"))];
        await Player.AddToInput(songs);
        TidyPlan plan = Plan();
        IReadOnlyList<TransferItem> items = TransferPlanner.Tidy(Player.Snapshot, plan.Changes, plan.EmptiedFolders(plan.Changes));
        items[0].PropertyChanged += (_, _) =>
        {
            if (items[0].IsFinished)
            {
                Player.Queue.Stop();
            }
        };

        await Player.Run(items);

        Assert.Equal(TransferState.Done, items[0].State);
        Assert.All(items.Skip(1), i => Assert.NotEqual(TransferState.Done, i.State));
        IReadOnlyList<(string Path, long Size)> files = Player.MusicFiles();
        foreach (SongChange change in plan.Changes)
        {
            int copies = files.Count(f => DevicePath.AreSame(f.Path, change.Path) || DevicePath.AreSame(f.Path, change.NewPath));
            Assert.Equal(1, copies);
        }

        Assert.DoesNotContain(files, f => f.Path.Contains(PartialFiles.Prefix, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExportRecording_CopiesItToThePc_NumbersATakenName_AndOnlyReadsThePlayer()
    {
        FolderNode? found = Files(Player.Snapshot.Areas[2].Tree).FirstOrDefault();
        Assert.SkipWhen(found is null, "The player has no recordings to export.");
        FolderNode recording = found!;
        string pc = Player.PcFolder("Exports");

        PlayerSession.AssertDone(await Player.Run(TransferPlanner.Export(Player.Snapshot, recording, pc)));
        PlayerSession.AssertDone(await Player.Run(TransferPlanner.Export(Player.Snapshot, recording, pc)));

        string first = Path.Combine(pc, recording.Name);
        string second = Path.Combine(pc, Path.GetFileNameWithoutExtension(recording.Name) + " (2)" + Path.GetExtension(recording.Name));
        Assert.Equal(recording.Size, new FileInfo(first).Length);
        Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(second));
        Assert.Equal(
            Player.Use((storage, _) =>
            {
                using Stream source = storage.OpenRead(recording.Path);
                using var copy = new MemoryStream();
                source.CopyTo(copy);
                return copy.ToArray();
            }),
            File.ReadAllBytes(first));
    }

    [Fact]
    public async Task Audiobook_TagsCanBeReadAndChanged()
    {
        Assert.SkipWhen(Player.Snapshot.Areas[1].Tree is null, "The player has no Audiobooks folder.");
        var before = new SongTags("Chapter 1", Player.Artist, "TD Book", 1);
        await Player.Run([TransferPlanner.NewFolder(Player.Snapshot, ContentArea.AudiobooksPath, DevicePath.Name(Player.BooksFolder))]);
        PlayerSession.AssertDone(await Player.Run(TransferPlanner.Add(Player.Snapshot, [Player.PcSong("01.mp3", before)], Player.BooksFolder)));
        string path = Player.BooksFolder + "\\01.mp3";

        Assert.Equal(before, Player.ReadTags(path));

        var after = new SongTags("Chapter One", Player.Artist, "TD Book", 1);
        var song = new FolderNode("01.mp3", path, IsFolder: false, Size: 0, Children: []);
        PlayerSession.AssertDone(await Player.Run(TransferPlanner.EditTags(Player.Snapshot, song, new TagEdit(TagFields.Title, after))));

        Assert.Equal(after, Player.ReadTags(path));
    }

    [Fact]
    public void WarningScan_ListsExactlyTheFilesThePlayerCantPlayOrWontFind()
    {
        DeviceSnapshot snapshot = Player.Snapshot;
        DeviceCapability capability = snapshot.Capability;

        IReadOnlyList<PlayerWarning> warnings = PlayerWarnings.Scan(snapshot);

        var expected = new List<string>();
        foreach (ContentArea area in snapshot.Areas.Where(a => a.Tree is not null))
        {
            int areaLevels = DevicePath.Segments(area.Tree!.Path).Count;
            foreach (FolderNode file in Files(area.Tree))
            {
                bool playable = capability.Formats.Contains(Path.GetExtension(file.Name).TrimStart('.'), StringComparer.OrdinalIgnoreCase);
                bool tooDeep = DevicePath.Segments(file.Path).Count - 1 - areaLevels > capability.MaxDepth;
                if (!playable || tooDeep)
                {
                    expected.Add(file.Path);
                }
            }
        }

        Assert.Equal(expected.Order(StringComparer.OrdinalIgnoreCase), warnings.Where(w => !w.IsFolder).Select(w => w.Path).Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(warnings, w => Assert.False(string.IsNullOrWhiteSpace(w.Reason)));
    }

    private static IEnumerable<FolderNode> Files(FolderNode? node) =>
        node is null ? [] : node.IsFolder ? node.Children.SelectMany(Files) : [node];

    // Plans a tidy-up of the input folder only, as the window does for a selected folder.
    private TidyPlan Plan()
    {
        FolderNode tree = Player.MusicTree();
        FolderNode input = Find(tree, Player.InputFolder);
        IReadOnlyList<ScannedSong> songs = TidyScan.Read(TidyPlanner.FilesIn(input), Player.ReadTags, null, CancellationToken.None);
        return TidyPlanner.Plan(Player.Snapshot.Capability, tree, songs, TidyOptions.Both);
    }

    private static FolderNode Find(FolderNode tree, string path) =>
        DevicePath.AreSame(tree.Path, path)
            ? tree
            : tree.Children.Select(c => DevicePath.AreSame(c.Path, path) || (c.IsFolder && IsInside(c.Path, path)) ? Find(c, path) : null)
                .FirstOrDefault(n => n is not null) ?? throw new InvalidOperationException("Not on the player: " + path);

    private static bool IsInside(string folder, string path) =>
        path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
}
