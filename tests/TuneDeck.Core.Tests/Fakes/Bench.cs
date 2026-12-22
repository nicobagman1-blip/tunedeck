using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Transfers;
using TuneDeck.Core.Trash;

namespace TuneDeck.Core.Tests.Fakes;

/// <summary>A fake Walkman, a temporary PC folder with trash and staging, and the operations over them.</summary>
public sealed class Bench : IDisposable
{
    public Bench(FakeStorage? player = null)
    {
        Player = player ?? Players.Walkman();
        Root = Path.Combine(Path.GetTempPath(), "tunedeck-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Trash = new TrashStore(Path.Combine(Root, "Trash"), Time, Log);
        Capability = new DeviceBrowser(Player).ReadCapability();
    }

    public FakeStorage Player { get; }

    public string Root { get; }

    public ManualTime Time { get; } = new(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero));

    public ListLog Log { get; } = new();

    public TrashStore Trash { get; }

    public DeviceCapability Capability { get; }

    public string Staging => Path.Combine(Root, "Staging");

    public FakeTagFiles Tags { get; } = new();

    public PlayerOperations Ops => new(Player, Capability, Trash, Staging, Tags, Log);

    /// <summary>True when no staging copy is left behind.</summary>
    public bool StagingIsEmpty => !Directory.Exists(Staging) || !Directory.EnumerateFileSystemEntries(Staging).Any();

    /// <summary>Creates a file on the "PC" with recognisable content.</summary>
    public string PcFile(string name, int size = 4000)
    {
        string path = Path.Combine(Root, "pc", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Enumerable.Range(0, size).Select(i => (byte)(i % 251)).ToArray());
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder is harmless.
        }
    }
}
