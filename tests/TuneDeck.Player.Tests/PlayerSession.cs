using System.Globalization;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;
using TuneDeck.Core.Trash;
using TuneDeck.Device;
using TuneDeck.Tags;
using TuneDeck.TestSupport;

namespace TuneDeck.Player.Tests;

/// <summary>
/// The plugged-in Walkman, for tests that change it. Every change goes into folders made for this run
/// (an input and an artist folder in Music, a books folder in Audiobooks), which must not exist yet; they are
/// removed afterwards, and the rest of the Music, Audiobooks and Recordings folders is checked to be exactly as
/// it was. Removed files go to a temporary trash, not the user's.
/// </summary>
public sealed class PlayerSession : IDisposable
{
    /// <summary>Environment variable that opts in to tests that write to the real player.</summary>
    public const string OptIn = "TUNEDECK_PLAYER_TESTS";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "tunedeck-player-tests", Guid.NewGuid().ToString("N"));
    private readonly IReadOnlyList<(string Path, long Size)> _before;
    private readonly IReadOnlyList<(string Path, long Size)> _booksBefore;
    private readonly IReadOnlyList<(string Path, long Size)> _recordingsBefore;
    private readonly TrashStore _trash;
    private readonly AtlTagFiles _tags = new();

    private PlayerSession(PlayerConnection connection, DeviceSnapshot snapshot)
    {
        Connection = connection;
        Snapshot = snapshot;
        Directory.CreateDirectory(_root);
        _trash = new TrashStore(Path.Combine(_root, "Trash"), TimeProvider.System, Log);
        string run = DateTime.Now.ToString("yyMMddHHmmss", CultureInfo.InvariantCulture);
        Artist = "TD Artist " + run;
        InputFolder = Snapshot.Capability.MusicRoot + "TD-input-" + run;
        ArtistFolder = Snapshot.Capability.MusicRoot + Artist;
        BooksFolder = ContentArea.AudiobooksPath + "TD-books-" + run;
        _before = MusicFiles();
        _booksBefore = FilesUnder(ContentArea.AudiobooksPath);
        _recordingsBefore = FilesUnder(ContentArea.RecordingsPath);
        if (_before.Concat(_booksBefore).Any(f => IsTestPath(f.Path)) || Exists(BooksFolder))
        {
            throw new InvalidOperationException("A test folder already exists on the player; nothing was changed.");
        }

        Queue = new TransferQueue(Connection, Operations, Log);
    }

    /// <summary>True when the person running the tests opted in.</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable(OptIn) == "1";

    public PlayerConnection Connection { get; }

    public DeviceSnapshot Snapshot { get; }

    public TransferQueue Queue { get; }

    public ListLog Log { get; } = new();

    /// <summary>Artist name used by this run's songs, so arranged songs land in <see cref="ArtistFolder"/>.</summary>
    public string Artist { get; }

    public string InputFolder { get; }

    public string ArtistFolder { get; }

    /// <summary>This run's folder in Audiobooks.</summary>
    public string BooksFolder { get; }

    /// <summary>A folder on the PC for this run, removed afterwards.</summary>
    public string PcFolder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    /// <summary>Connects to the plugged-in Sony player, or returns null when there is none.</summary>
    public static PlayerSession? TryOpen()
    {
        var connection = new PlayerConnection(new MediaDeviceDiscovery(), new ListLog());
        DeviceSnapshot? snapshot = connection.Refresh().Snapshot;
        if (snapshot is null)
        {
            connection.Dispose();
            return null;
        }

        return new PlayerSession(connection, snapshot);
    }

    /// <summary>A silent MP3 on the PC, with the given tags written as ID3v2.3 (none when null).</summary>
    public string PcSong(string name, SongTags? tags = null)
    {
        string path = Path.Combine(_root, "pc", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        byte[]? id3 = tags is null
            ? null
            : AudioFixtures.Id3v23(
                [("TIT2", tags.Title), ("TPE1", tags.Artist), ("TALB", tags.Album), ("TRCK", tags.TrackNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty)]);
        File.WriteAllBytes(path, AudioFixtures.Mp3(id3));
        return path;
    }

    /// <summary>Runs queue items to the end and returns them.</summary>
    public async Task<IReadOnlyList<TransferItem>> Run(IReadOnlyList<TransferItem> items)
    {
        Queue.Enqueue(items);
        await Queue.Completion;
        return items;
    }

    /// <summary>Creates the input folder and adds the songs to it.</summary>
    public async Task AddToInput(params string[] localPaths)
    {
        if (!Exists(InputFolder))
        {
            await Run([TransferPlanner.NewFolder(Snapshot, Snapshot.Capability.MusicRoot, Path.GetFileName(InputFolder))]);
        }

        AssertDone(await Run(TransferPlanner.Add(Snapshot, localPaths, InputFolder)));
    }

    public static void AssertDone(IEnumerable<TransferItem> items) =>
        Assert.All(items, i => Assert.True(i.State == TransferState.Done, $"'{i.Title}' ended {i.State}: {i.Message}"));

    public T Use<T>(Func<IDeviceStorage, PlayerOperations, T> action)
    {
        T result = default!;
        Connection.Use(Snapshot.Device.Id, (storage, capability) => result = action(storage, Operations(storage, capability)));
        return result;
    }

    public FolderNode MusicTree() => Use((storage, _) => new DeviceBrowser(storage).BuildTree(Snapshot.Capability.MusicRoot)!);

    public SongTags ReadTags(string path) => Use((_, ops) => TagRules.Clean(ops.ReadTags(path)));

    public long? SizeOf(string path) => MusicFiles().Where(f => DevicePath.AreSame(f.Path, path)).Select(f => (long?)f.Size).FirstOrDefault();

    public bool Exists(string path) => Use((storage, _) =>
    {
        string? parent = new DeviceBrowser(storage).ResolveFolder(DevicePath.Parent(path));
        string name = DevicePath.Name(path);
        return parent is not null && storage.ListFolder(parent).Any(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
    });

    /// <summary>Every file under the Music folder, with its size.</summary>
    public IReadOnlyList<(string Path, long Size)> MusicFiles() => FilesUnder(Snapshot.Capability.MusicRoot);

    /// <summary>Every file under a folder, with its size; empty if the player has no such folder.</summary>
    public IReadOnlyList<(string Path, long Size)> FilesUnder(string root) => Use((storage, _) =>
    {
        string? resolved = new DeviceBrowser(storage).ResolveFolder(root);
        if (resolved is null)
        {
            return (IReadOnlyList<(string, long)>)[];
        }

        var files = new List<(string, long)>();
        void Walk(string folder)
        {
            foreach (DeviceEntry entry in storage.ListFolder(folder))
            {
                string path = DevicePath.Combine(folder, entry.Name);
                if (entry.IsFolder)
                {
                    Walk(path);
                }
                else
                {
                    files.Add((path, entry.Size));
                }
            }
        }

        Walk(resolved);
        return files;
    });

    /// <summary>Removes this run's folders, then checks the rest of the Music folder is as it was.</summary>
    public void Dispose()
    {
        try
        {
            Queue.Dispose();
            foreach (string folder in new[] { InputFolder, ArtistFolder, BooksFolder }.Where(Exists))
            {
                Use((_, ops) =>
                {
                    ops.Delete(folder, null, CancellationToken.None);
                    return true;
                });
            }

            Assert.Equal(_before.Order(), MusicFiles().Order());
            Assert.Equal(_booksBefore.Order(), FilesUnder(ContentArea.AudiobooksPath).Order());
            Assert.Equal(_recordingsBefore.Order(), FilesUnder(ContentArea.RecordingsPath).Order());
        }
        finally
        {
            Connection.Dispose();
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temp folder is harmless.
            }
        }
    }

    private bool IsTestPath(string path) =>
        path.StartsWith(InputFolder + "\\", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(ArtistFolder + "\\", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(BooksFolder + "\\", StringComparison.OrdinalIgnoreCase);

    private PlayerOperations Operations(IDeviceStorage storage, Core.Capabilities.DeviceCapability capability) =>
        new(storage, capability, _trash, Path.Combine(_root, "Staging"), _tags, Log);
}
