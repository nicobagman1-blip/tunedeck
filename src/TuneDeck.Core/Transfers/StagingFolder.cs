using TuneDeck.Core.Logging;

namespace TuneDeck.Core.Transfers;

/// <summary>
/// A fresh local folder for copies in transit (a move, a tag edit), deleted when disposed. Copies are
/// made only here, never next to the user's own files (ADR 0006, ADR 0007).
/// </summary>
public sealed class StagingFolder : IDisposable
{
    /// <summary>Staging folders older than this are left over from a crash and removed by <see cref="Purge"/>.</summary>
    public static readonly TimeSpan LeftoverAge = TimeSpan.FromDays(1);

    private readonly IAppLog _log;

    private StagingFolder(string path, IAppLog log)
    {
        Path = path;
        _log = log;
    }

    /// <summary>The folder's full path.</summary>
    public string Path { get; }

    /// <summary>Creates a new, empty folder below <paramref name="root"/>.</summary>
    /// <param name="root">The staging root; created when needed.</param>
    /// <param name="log">Where a failed clean-up is recorded.</param>
    public static StagingFolder Create(string root, IAppLog log)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(log);
        string path = System.IO.Path.Combine(System.IO.Path.GetFullPath(root), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return new StagingFolder(path, log);
    }

    /// <summary>
    /// Deletes staging folders left by a crash: those older than <see cref="LeftoverAge"/>, so a folder another
    /// running copy of TuneDeck is using now is kept. Never throws.
    /// </summary>
    /// <param name="root">The staging root.</param>
    /// <param name="time">The clock.</param>
    /// <param name="log">Where removals and failures are recorded.</param>
    /// <returns>How many folders were removed.</returns>
    public static int Purge(string root, TimeProvider time, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        int removed = 0;
        try
        {
            if (!Directory.Exists(root))
            {
                return 0;
            }

            DateTime cutoff = time.GetUtcNow().UtcDateTime - LeftoverAge;
            foreach (string folder in Directory.EnumerateDirectories(root))
            {
                if (Guid.TryParseExact(System.IO.Path.GetFileName(folder), "N", out _) && Directory.GetCreationTimeUtc(folder) < cutoff)
                {
                    Directory.Delete(folder, recursive: true);
                    removed++;
                }
            }

            if (removed > 0)
            {
                log.Info($"Removed {removed} staging folder(s) left from an earlier run.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Failure("Removing old staging folders failed; trying again next start.", ex);
        }

        return removed;
    }

    /// <summary>A path for a file named after a device file, directly inside this folder (T1).</summary>
    /// <param name="deviceName">The file's name on the player, or a PC file name.</param>
    public string FileFor(string deviceName) => LocalPaths.Combine(Path, deviceName);

    /// <summary>Deletes the folder and its contents. A failure is logged, not thrown, so it can't hide the real outcome.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Failure($"Could not remove staging folder '{System.IO.Path.GetFileName(Path)}'; it is removed on a later start.", ex);
        }
    }
}
