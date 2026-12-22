using System.Globalization;
using System.Windows.Data;
using TuneDeck.Core;

namespace TuneDeck.App.Converters;

/// <summary>Shows a byte count the way Explorer does.</summary>
public sealed class ByteSizeConverter : IValueConverter
{
    /// <inheritdoc/>
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is long bytes ? ByteSize.Format(bytes, CultureInfo.CurrentCulture) : string.Empty;

    /// <inheritdoc/>
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
