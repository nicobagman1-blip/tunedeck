using System.Globalization;
using System.Windows.Data;
using TuneDeck.Core.Transfers;

namespace TuneDeck.App.Converters;

/// <summary>Shows a queue item's state in words.</summary>
public sealed class TransferStateConverter : IValueConverter
{
    /// <inheritdoc/>
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        TransferState.Waiting => "Waiting",
        TransferState.Running => "Working…",
        TransferState.Done => "Done",
        TransferState.Refused => "Refused",
        TransferState.Failed => "Failed",
        TransferState.NotStarted => "Not started",
        _ => string.Empty,
    };

    /// <inheritdoc/>
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
