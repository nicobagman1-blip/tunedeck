using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Arrange;

/// <summary>
/// Reads the tags of every song a tidy-up looks at (Q18). It runs only when the user asks for a preview, never on
/// connect, and reads one song at a time so it can be cancelled between songs.
/// </summary>
public static class TidyScan
{
    /// <summary>Reason a file that is not an MP3 or WMA song stays as it is.</summary>
    public const string NotASong = "Not an MP3 or WMA song, so it stays as it is.";

    /// <summary>
    /// Scans <paramref name="files"/>. A song whose tags can't be read is kept with the reason; a device failure
    /// (<see cref="DeviceException"/>) or cancellation ends the scan.
    /// </summary>
    /// <param name="files">Files from <see cref="TidyPlanner.FilesIn"/>.</param>
    /// <param name="readTags">Reads one song's tags from the player (<see cref="PlayerOperations.ReadTags"/>).</param>
    /// <param name="progress">Receives the number of files done.</param>
    /// <param name="cancel">Checked before each song.</param>
    public static IReadOnlyList<ScannedSong> Read(IReadOnlyList<FolderNode> files, Func<string, SongTags> readTags, IProgress<int>? progress, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(readTags);
        var songs = new List<ScannedSong>(files.Count);
        foreach (FolderNode file in files)
        {
            cancel.ThrowIfCancellationRequested();
            songs.Add(ReadOne(file, readTags));
            progress?.Report(songs.Count);
        }

        return songs;
    }

    private static ScannedSong ReadOne(FolderNode file, Func<string, SongTags> readTags)
    {
        if (!TagRules.IsEditableFormat(file.Name))
        {
            return new ScannedSong(file.Path, file.Size, null, NotASong);
        }

        if (TagRules.CheckSize(file.Size) is { } tooLarge)
        {
            return new ScannedSong(file.Path, file.Size, null, tooLarge);
        }

        try
        {
            return new ScannedSong(file.Path, file.Size, readTags(file.Path), null);
        }
        catch (TransferRefusedException ex)
        {
            return new ScannedSong(file.Path, file.Size, null, ex.Message);
        }
    }
}
