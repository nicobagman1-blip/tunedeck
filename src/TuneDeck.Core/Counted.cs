using System.Globalization;

namespace TuneDeck.Core;

/// <summary>Counts in words for the UI: "1 file", "3 files", never "3 file(s)".</summary>
public static class Counted
{
    /// <summary>The count followed by the singular for one, else the plural.</summary>
    /// <param name="count">How many; not negative.</param>
    /// <param name="singular">The noun for one, such as "file".</param>
    /// <param name="plural">The noun for other counts; by default <paramref name="singular"/> + "s".</param>
    public static string Of(int count, string singular, string? plural = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        string noun = count == 1 ? singular : plural ?? singular + "s";
        return string.Create(CultureInfo.CurrentCulture, $"{count} {noun}");
    }
}
