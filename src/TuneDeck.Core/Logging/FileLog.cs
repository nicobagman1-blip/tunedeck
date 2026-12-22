using System.Globalization;
using System.Text;

namespace TuneDeck.Core.Logging;

/// <summary>
/// Appends to one log file per day in a folder, by default <c>%LOCALAPPDATA%\TuneDeck\logs\</c>.
/// Logging never throws: a full disk must not take the app down.
/// </summary>
/// <param name="directory">Folder for the log files; created on first write.</param>
/// <param name="time">Clock, replaceable in tests.</param>
public sealed class FileLog(string directory, TimeProvider time) : IAppLog
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly Lock _gate = new();

    /// <summary>The default log folder.</summary>
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Product.Name, "logs");

    /// <summary>The file today's entries go to.</summary>
    public string CurrentFile =>
        Path.Combine(directory, $"tunedeck-{time.GetUtcNow().ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");

    /// <inheritdoc/>
    public void Info(string message) => Write("INFO ", message, null);

    /// <inheritdoc/>
    public void Failure(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private void Write(string level, string message, Exception? exception)
    {
        var line = new StringBuilder()
            .Append(time.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture))
            .Append(' ').Append(level).Append(' ').Append(message);
        if (exception is not null)
        {
            line.AppendLine().Append(exception);
        }

        line.AppendLine();
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(directory);
                File.AppendAllText(CurrentFile, line.ToString(), Utf8NoBom);
            }
            catch (IOException)
            {
                // Nowhere left to report it; the app keeps running.
            }
            catch (UnauthorizedAccessException)
            {
                // Same as above.
            }
        }
    }
}
