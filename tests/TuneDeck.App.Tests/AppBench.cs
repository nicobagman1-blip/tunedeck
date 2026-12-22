using System.IO;
using TuneDeck.App.ViewModels;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Transfers;
using TuneDeck.TestSupport;

namespace TuneDeck.App.Tests;

/// <summary>The app's main view model wired as App.xaml.cs wires it, over a fake Walkman instead of MTP.</summary>
public sealed class AppBench : IDisposable
{
    private readonly Bench _bench;

    /// <summary>Must be created on <see cref="UiThread"/>.</summary>
    public AppBench(FakeStorage player)
    {
        _bench = new Bench(player);
        Discovery.Plugged.Add(() => player);
        Connection = new PlayerConnection(Discovery, _bench.Log);
        PlayerOperations Operations(IDeviceStorage storage, DeviceCapability capability) =>
            new(storage, capability, _bench.Trash, _bench.Staging, _bench.Tags, _bench.Log);
        Queue = new TransferQueue(Connection, Operations, _bench.Log);
        ViewModel = new MainViewModel(
            Connection,
            Queue,
            Operations,
            _bench.Tags,
            _bench.Trash,
            _bench.Log);
    }

    public FakeStorage Player => _bench.Player;

    public FakeDiscovery Discovery { get; } = new();

    public PlayerConnection Connection { get; }

    public TransferQueue Queue { get; }

    public MainViewModel ViewModel { get; }

    public ListLog Log => _bench.Log;

    public Core.Trash.TrashStore Trash => _bench.Trash;

    public AreaViewModel Music => ViewModel.Areas[0];

    public AreaViewModel Audiobooks => ViewModel.Areas[1];

    public AreaViewModel Recordings => ViewModel.Areas[2];

    /// <summary>A file on the "PC", for adding.</summary>
    public string PcFile(string name) => _bench.PcFile(name);

    /// <summary>A new, empty folder on the "PC", for exports.</summary>
    public string PcFolder(string name) => Directory.CreateDirectory(Path.Combine(_bench.Root, name)).FullName;

    /// <summary>Waits for the queue to finish and the tree to be read again, as the window would.</summary>
    public async Task Settle()
    {
        await Queue.Completion;
        await UiThread.Until(() => !ViewModel.IsQueueRunning && !ViewModel.IsBusy, "the queue is done and the player read again");
    }

    public void Dispose()
    {
        Queue.Dispose();
        Connection.Dispose();
        _bench.Dispose();
    }
}
