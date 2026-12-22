using MediaDevices;
using TuneDeck.Core.Devices;

namespace TuneDeck.Device.Tests;

public class GuardTests
{
    // What MediaDevices 2.0 threw when the real NWZ-B172F was unplugged mid-upload (step 3 manual test).
    private static AggregateException UnplugAsThrownByTheLibrary() =>
        new("Exception inside ThreadSafeWorker", new MediaDeviceException("COM Error 0x80070002 in IPortableDevice.Open"));

    [Fact]
    public void LibraryUnplugError_IsADeviceFailure() =>
        Assert.True(Guard.IsDeviceFailure(UnplugAsThrownByTheLibrary()));

    [Fact]
    public void MediaDeviceException_IsADeviceFailure() =>
        Assert.True(Guard.IsDeviceFailure(new MediaDeviceException("COM error")));

    [Fact]
    public void Run_TurnsTheLibraryUnplugErrorIntoDeviceException()
    {
        var ex = Assert.Throws<DeviceException>(() => Guard.Run<int>("uploading", () => throw UnplugAsThrownByTheLibrary()));

        Assert.IsType<AggregateException>(ex.InnerException);
    }

    [Fact]
    public void Bug_IsNotADeviceFailure() =>
        Assert.False(Guard.IsDeviceFailure(new ArgumentException("bug")));

    [Fact]
    public void AggregateHoldingABug_IsNotADeviceFailure() =>
        Assert.False(Guard.IsDeviceFailure(new AggregateException(new MediaDeviceException("x"), new ArgumentException("bug"))));

    [Fact]
    public void EmptyAggregate_IsNotADeviceFailure() =>
        Assert.False(Guard.IsDeviceFailure(new AggregateException()));
}
