using TuneDeck.Core.Devices;

namespace TuneDeck.Core.Tests.Fakes;

/// <summary>Discovery over a changeable set of fake players; each Open hands out a fresh storage.</summary>
public sealed class FakeDiscovery : IDeviceDiscovery
{
    public List<Func<FakeStorage>> Plugged { get; } = [];

    public HashSet<string> FailingIds { get; } = [];

    public List<FakeStorage> Opened { get; } = [];

    public bool ListFails { get; set; }

    public IReadOnlyList<DeviceInfo> ListDevices()
    {
        if (ListFails)
        {
            throw new DeviceException("Listing failed.");
        }

        return Plugged.Select(make => make().Device).ToList();
    }

    public IDeviceStorage Open(DeviceInfo device)
    {
        if (FailingIds.Contains(device.Id))
        {
            throw new DeviceException("Access denied.");
        }

        FakeStorage storage = Plugged.Select(make => make()).Single(s => s.Device.Id == device.Id);
        Opened.Add(storage);
        return storage;
    }
}
