using TuneDeck.Core.Browsing;

namespace TuneDeck.Core.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Core_DoesNotReferenceTheDeviceLibrary() =>
        Assert.DoesNotContain(
            typeof(DeviceBrowser).Assembly.GetReferencedAssemblies(),
            a => a.Name!.StartsWith("MediaDevices", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Tests_DoNotLoadTheDeviceLibrary() =>
        Assert.DoesNotContain(
            typeof(ArchitectureTests).Assembly.GetReferencedAssemblies(),
            a => a.Name!.StartsWith("MediaDevices", StringComparison.OrdinalIgnoreCase) || a.Name == "TuneDeck.Device");
}
