namespace TuneDeck.Core.Tests;

public class CountedTests
{
    [Theory]
    [InlineData(0, "0 files")]
    [InlineData(1, "1 file")]
    [InlineData(2, "2 files")]
    [InlineData(1000, "1000 files")]
    public void Of_UsesTheSingularOnlyForOne(int count, string expected) =>
        Assert.Equal(expected, Counted.Of(count, "file"));

    [Fact]
    public void Of_TakesAnIrregularPlural() =>
        Assert.Equal("2 of these", Counted.Of(2, "of this", "of these"));

    [Fact]
    public void Of_RefusesANegativeCount() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Counted.Of(-1, "file"));
}
