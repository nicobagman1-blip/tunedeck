using System.Globalization;

namespace TuneDeck.Core;

/// <summary>Formats byte counts the way Explorer does: 1 KB = 1024 bytes, three significant digits, cut off.</summary>
public static class ByteSize
{
    private static readonly string[] Units = ["bytes", "KB", "MB", "GB", "TB"];

    /// <summary>Formats a byte count, such as "1.79 GB".</summary>
    /// <param name="bytes">The count; negative values are shown as 0.</param>
    /// <param name="culture">Culture for the decimal separator.</param>
    public static string Format(long bytes, CultureInfo culture)
    {
        double value = Math.Max(0, bytes);
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        if (unit == 0)
        {
            return string.Create(culture, $"{value:0} {Units[0]}");
        }

        // Explorer truncates rather than rounds (1.7985 GB shows as 1.79 GB), so the numbers match it.
        int decimals = value < 10 ? 2 : value < 100 ? 1 : 0;
        double scale = Math.Pow(10, decimals);
        double truncated = Math.Floor(value * scale) / scale;
        return string.Create(culture, $"{truncated:0.##} {Units[unit]}");
    }
}
