using System.Globalization;

namespace TuneDeck.Core.Tests;

public class ByteSizeTests
{
    [Theory]
    [InlineData(0, "0 bytes")]
    [InlineData(-5, "0 bytes")]
    [InlineData(1023, "1023 bytes")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(371_427_379, "354 MB")]
    [InlineData(35_427_379, "33.7 MB")]
    [InlineData(2_040_109_466, "1.9 GB")]
    public void FormatsWithThreeSignificantDigits(long bytes, string expected) =>
        Assert.Equal(expected, ByteSize.Format(bytes, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData(1_931_083_776, "1.79 GB")]
    [InlineData(1_091_321_856, "1.01 GB")]
    public void MatchesExplorer_ForTheNwzB172f(long bytes, string expected) =>
        Assert.Equal(expected, ByteSize.Format(bytes, CultureInfo.InvariantCulture));

    [Fact]
    public void UsesTheCulturesDecimalSeparator() =>
        Assert.Equal("1,79 GB", ByteSize.Format(1_931_083_776, CultureInfo.GetCultureInfo("nl-NL")));
}
