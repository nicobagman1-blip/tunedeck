using System.Buffers.Binary;
using System.Text;

namespace TuneDeck.TestSupport;

/// <summary>
/// Tiny audio files built byte by byte, so no binary fixtures (or anyone's music) live in the repo:
/// MPEG-1 Layer III frames of silence, and a minimal ASF (WMA) header with no audio packets.
/// </summary>
public static class AudioFixtures
{
    private const int Mp3FrameLength = 417; // 128 kbit/s, 44.1 kHz, no padding.

    private static readonly Guid AsfHeader = new("75B22630-668E-11CF-A6D9-00AA0062CE6C");
    private static readonly Guid AsfFileProperties = new("8CABDCA1-A947-11CF-8EE4-00C00C205365");
    private static readonly Guid AsfStreamProperties = new("B7DC0791-A9B7-11CF-8EE6-00C00C205365");
    private static readonly Guid AsfHeaderExtension = new("5FBF03B5-A92E-11CF-8EE3-00C00C205365");
    private static readonly Guid AsfReserved1 = new("ABD3D211-A9BA-11CF-8EE6-00C00C205365");
    private static readonly Guid AsfContentDescription = new("75B22633-668E-11CF-A6D9-00AA0062CE6C");
    private static readonly Guid AsfData = new("75B22636-668E-11CF-A6D9-00AA0062CE6C");
    private static readonly Guid AsfAudioMedia = new("F8699E40-5B4D-11CF-A8FD-00805F5C442B");
    private static readonly Guid AsfNoErrorCorrection = new("20FB5700-5B55-11CF-A8FD-00805F5C442B");

    /// <summary>About a second of MP3 silence, optionally after an ID3v2 tag.</summary>
    public static byte[] Mp3(byte[]? id3v2 = null, int frames = 40)
    {
        var bytes = new List<byte>(id3v2 ?? []);
        for (int i = 0; i < frames; i++)
        {
            byte[] frame = new byte[Mp3FrameLength];
            frame[0] = 0xFF;
            frame[1] = 0xFB; // MPEG-1, Layer III, no CRC.
            frame[2] = 0x90; // 128 kbit/s, 44.1 kHz.
            frame[3] = 0x00; // Stereo.
            bytes.AddRange(frame);
        }

        return [.. bytes];
    }

    /// <summary>An ID3v2.3 tag with text frames such as ("TIT2", "Title"), Latin-1 encoded.</summary>
    public static byte[] Id3v23(params (string Id, string Text)[] frames)
    {
        var body = new List<byte>();
        foreach ((string id, string text) in frames)
        {
            byte[] data = [0x00, .. Encoding.Latin1.GetBytes(text)];
            body.AddRange(Encoding.ASCII.GetBytes(id));
            body.AddRange(BigEndian(data.Length));
            body.AddRange(new byte[2]);
            body.AddRange(data);
        }

        return [.. Id3Header(body.Count), .. body];
    }

    /// <summary>An ID3v2.3 header claiming <paramref name="size"/> bytes of tag, followed by nothing.</summary>
    public static byte[] Id3Header(int size) =>
    [
        (byte)'I', (byte)'D', (byte)'3', 0x03, 0x00, 0x00,
        (byte)((size >> 21) & 0x7F), (byte)((size >> 14) & 0x7F), (byte)((size >> 7) & 0x7F), (byte)(size & 0x7F),
    ];

    /// <summary>A minimal WMA file: ASF header with file and stream properties, optionally a title and author.</summary>
    public static byte[] Wma(string? title = null, string? author = null)
    {
        List<byte[]> children =
        [
            AsfObject(AsfFileProperties, FileProperties()),
            AsfObject(AsfStreamProperties, StreamProperties()),
            AsfObject(AsfHeaderExtension, [.. AsfReserved1.ToByteArray(), .. Little16(6), .. Little32(0)]),
        ];
        if (title is not null || author is not null)
        {
            children.Add(AsfObject(AsfContentDescription, ContentDescription(title ?? string.Empty, author ?? string.Empty)));
        }

        byte[] header = AsfObject(AsfHeader, [.. Little32(children.Count), 0x01, 0x02, .. children.SelectMany(c => c)]);
        byte[] data = AsfObject(AsfData, [.. Guid.Empty.ToByteArray(), .. Little64(0), 0x01, 0x01]);
        byte[] file = [.. header, .. data];

        // File Properties carries the total size at offset 40 of its body; patch it now that it is known.
        int fileSizeAt = 30 + 24 + 16;
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(fileSizeAt), (ulong)file.Length);
        return file;
    }

    private static byte[] FileProperties() =>
    [
        .. Guid.Empty.ToByteArray(),
        .. Little64(0), // File size, patched later.
        .. Little64(0), // Creation date.
        .. Little64(0), // Data packets.
        .. Little64(10_000_000), // Play duration: 1 s in 100 ns units.
        .. Little64(10_000_000), // Send duration.
        .. Little64(0), // Preroll (ms).
        .. Little32(2), // Seekable.
        .. Little32(1487), // Min packet size.
        .. Little32(1487), // Max packet size.
        .. Little32(128_000), // Max bitrate.
    ];

    private static byte[] StreamProperties()
    {
        byte[] waveFormat =
        [
            .. Little16(0x0161), // WMA v2.
            .. Little16(2),
            .. Little32(44_100),
            .. Little32(16_000),
            .. Little16(1487),
            .. Little16(16),
            .. Little16(10),
            .. new byte[10],
        ];
        return
        [
            .. AsfAudioMedia.ToByteArray(),
            .. AsfNoErrorCorrection.ToByteArray(),
            .. Little64(0),
            .. Little32(waveFormat.Length),
            .. Little32(0),
            .. Little16(1), // Stream number 1.
            .. Little32(0),
            .. waveFormat,
        ];
    }

    private static byte[] ContentDescription(string title, string author)
    {
        byte[] t = Encoding.Unicode.GetBytes(title + "\0");
        byte[] a = Encoding.Unicode.GetBytes(author + "\0");
        byte[] empty = Encoding.Unicode.GetBytes("\0");
        return
        [
            .. Little16(t.Length), .. Little16(a.Length), .. Little16(empty.Length), .. Little16(empty.Length), .. Little16(empty.Length),
            .. t, .. a, .. empty, .. empty, .. empty,
        ];
    }

    private static byte[] AsfObject(Guid id, byte[] body) => [.. id.ToByteArray(), .. Little64(24 + body.Length), .. body];

    private static byte[] Little16(int value)
    {
        byte[] b = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)value);
        return b;
    }

    private static byte[] Little32(int value)
    {
        byte[] b = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(b, value);
        return b;
    }

    private static byte[] Little64(long value)
    {
        byte[] b = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(b, value);
        return b;
    }

    private static byte[] BigEndian(int value)
    {
        byte[] b = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(b, value);
        return b;
    }
}
