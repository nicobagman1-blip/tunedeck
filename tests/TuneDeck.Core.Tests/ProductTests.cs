namespace TuneDeck.Core.Tests;

public class ProductTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void WindowTitle_WithoutDevice_SaysNoPlayerConnected(string? deviceName) =>
        Assert.Equal("TuneDeck - no player connected", Product.WindowTitle(deviceName));

    [Fact]
    public void WindowTitle_WithDevice_ShowsTrimmedDeviceName() =>
        Assert.Equal("TuneDeck - WALKMAN NWZ-B172F", Product.WindowTitle("  WALKMAN NWZ-B172F "));
}
