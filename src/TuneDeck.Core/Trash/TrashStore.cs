using System.Globalization;
using System.Text.Json;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Trash;

/// <summary>
/// The local trash (ADR 0004, threat model T4): every file deleted from the player is first copied to
/// <c>%LOCALAPPDATA%\TuneDeck\Trash\&lt;date&gt;\&lt;id&gt;\</c> and kept for <see cref="RetentionDays"/> days.
/// Each entry folder holds the copy and an <c>entry.json</c> with where it came from.
/// </summary>
/// <param name="root">Trash folder; created on first use.</param>
/// <param name="time">Clock, replaceable in tests.</param>
/// <param name="log">Where trash events and skipped entries are recorded.</param>
public sealed class TrashStore(string root, TimeProvider time, IAppLog log)
{
    /// <summary>How long deleted files are kept.</summary>
    public const int RetentionDays = 30;

    private const string EntryFile = "entry.json";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>The default trash folder.</summary>
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Product.Name, "Trash");

    /// <summary>The trash folder.</summary>
    public string Root { get; } = Path.GetFullPath(root);

    /// <summary>
    /// Copies a file from the player into the trash, verifies the copy's size, then deletes the file on
    /// the player. If the copy fails nothing is deleted; if the delete fails the copy is kept.
    /// The caller must hold <see cref="IDeviceStorage.AllowWrites"/>.
    /// </summary>
    /// <param name="storage">The opened storage.</param>
    /// <param name="path">File path on the player; every segment must be a safe name.</param>
    /// <param name="size">Size the player reports for the file.</param>
    public TrashEntry MoveToTrash(IDeviceStorage storage, string path, long size)
    {
        ArgumentNullException.ThrowIfNull(storage);
        if (!DevicePath.IsSafePath(path) || DevicePath.Segments(path).Count == 0)
        {
            throw new ArgumentException("Not a safe device path.", nameof(path));
        }

        DateTimeOffset now = time.GetLocalNow();
        string id = Guid.NewGuid().ToString("N");
        string folder = Path.Combine(Root, now.ToString(DateFormat, CultureInfo.InvariantCulture), id);
        Directory.CreateDirectory(folder);
        string localFile = LocalPaths.Combine(folder, DevicePath.Name(path));
        var entry = new TrashEntry(id, DevicePath.Normalize(path), size, now, storage.Device.FriendlyName, localFile);
        try
        {
            DeviceDownload.ToFile(storage, path, localFile, size);
            File.WriteAllText(Path.Combine(folder, EntryFile), JsonSerializer.Serialize(Record.From(entry)));
        }
        catch
        {
            Directory.Delete(folder, recursive: true);
            throw;
        }

        storage.DeleteFile(path);
        log.Info($"Moved '{entry.OriginalPath}' to the trash ({size} bytes).");
        return entry;
    }

    /// <summary>Lists the entries, newest first. Entries that fail any check are skipped and logged.</summary>
    public IReadOnlyList<TrashEntry> List()
    {
        if (!Directory.Exists(Root))
        {
            return [];
        }

        List<TrashEntry> entries = [];
        foreach (string dateFolder in Directory.EnumerateDirectories(Root))
        {
            if (ParseDate(dateFolder) is null)
            {
                continue;
            }

            foreach (string entryFolder in Directory.EnumerateDirectories(dateFolder))
            {
                if (Read(entryFolder) is { } entry)
                {
                    entries.Add(entry);
                }
            }
        }

        return entries.OrderByDescending(e => e.DeletedAt).ToList();
    }

    /// <summary>Removes an entry, for example after it was restored.</summary>
    /// <param name="entry">An entry from <see cref="List"/> or <see cref="MoveToTrash"/>.</param>
    public void Remove(TrashEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string entryFolder = Path.GetDirectoryName(entry.LocalFile) ?? throw new ArgumentException("Entry has no folder.", nameof(entry));
        string dateFolder = Path.GetDirectoryName(entryFolder) ?? string.Empty;
        if (!LocalPaths.IsDirectlyInside(dateFolder, Root))
        {
            throw new ArgumentException("Entry is not inside the trash.", nameof(entry));
        }

        Directory.Delete(entryFolder, recursive: true);
        if (!Directory.EnumerateFileSystemEntries(dateFolder).Any())
        {
            Directory.Delete(dateFolder);
        }
    }

    /// <summary>Deletes day folders older than <see cref="RetentionDays"/> days. Never throws.</summary>
    /// <returns>How many day folders were deleted.</returns>
    public int Purge()
    {
        int removed = 0;
        try
        {
            if (!Directory.Exists(Root))
            {
                return 0;
            }

            DateOnly cutoff = DateOnly.FromDateTime(time.GetLocalNow().DateTime).AddDays(-RetentionDays);
            foreach (string dateFolder in Directory.EnumerateDirectories(Root))
            {
                if (ParseDate(dateFolder) is { } date && date < cutoff)
                {
                    Directory.Delete(dateFolder, recursive: true);
                    removed++;
                }
            }

            if (removed > 0)
            {
                log.Info($"Emptied {removed} trash day folder(s) older than {RetentionDays} days.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Failure("Emptying old trash folders failed; trying again next start.", ex);
        }

        return removed;
    }

    private static DateOnly? ParseDate(string folder) =>
        DateOnly.TryParseExact(Path.GetFileName(folder), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date)
            ? date
            : null;

    // entry.json is data from disk: checked like any other untrusted input before it is used (T1).
    private TrashEntry? Read(string entryFolder)
    {
        try
        {
            Record? record = JsonSerializer.Deserialize<Record>(File.ReadAllText(Path.Combine(entryFolder, EntryFile)));
            string id = Path.GetFileName(entryFolder);
            if (record?.OriginalPath is not { } original
                || !DevicePath.IsSafePath(original)
                || DevicePath.Segments(original).Count == 0
                || !Guid.TryParseExact(id, "N", out _))
            {
                log.Failure($"Skipped trash entry '{id}': its record is invalid.");
                return null;
            }

            string localFile = LocalPaths.Combine(entryFolder, DevicePath.Name(original));
            if (!File.Exists(localFile) || new FileInfo(localFile).Length != record.Size)
            {
                log.Failure($"Skipped trash entry '{id}': its copy is missing or damaged.");
                return null;
            }

            return new TrashEntry(id, original, record.Size, record.DeletedAt, record.DeviceName ?? string.Empty, localFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            log.Failure($"Skipped trash entry '{Path.GetFileName(entryFolder)}': it could not be read.", ex);
            return null;
        }
    }

    private sealed record Record(string? OriginalPath, long Size, DateTimeOffset DeletedAt, string? DeviceName)
    {
        public static Record From(TrashEntry entry) => new(entry.OriginalPath, entry.Size, entry.DeletedAt, entry.DeviceName);
    }
}
