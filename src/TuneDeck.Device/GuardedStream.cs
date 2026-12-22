using TuneDeck.Core.Devices;

namespace TuneDeck.Device;

/// <summary>
/// Wraps a stream read from the device so an unplug in the middle of a read surfaces as
/// <see cref="DeviceException"/>, like every other device failure.
/// </summary>
/// <param name="inner">The library's stream; disposed with this one.</param>
/// <param name="path">Device path, for the log.</param>
internal sealed class GuardedStream(Stream inner, string path) : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => Guard.Run($"reading the size of '{path}'", () => inner.Length);

    public override long Position
    {
        get => Guard.Run($"reading '{path}'", () => inner.Position);
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        Guard.Run($"reading '{path}'", () => inner.Read(buffer, offset, count));

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try
            {
                inner.Dispose();
            }
            catch (Exception ex) when (Guard.IsDeviceFailure(ex))
            {
                // Already unplugged: nothing left to release.
            }
        }

        base.Dispose(disposing);
    }
}
