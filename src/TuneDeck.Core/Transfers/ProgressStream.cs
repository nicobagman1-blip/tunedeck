namespace TuneDeck.Core.Transfers;

/// <summary>A read-only wrapper that reports how much of a stream has been read, in steps of 1%.</summary>
/// <param name="inner">The stream to read; the caller keeps owning it.</param>
/// <param name="progress">Receives the fraction read, from 0 to 1; may be null.</param>
internal sealed class ProgressStream(Stream inner, IProgress<double>? progress) : Stream
{
    private int _lastPercent = -1;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = inner.Read(buffer, offset, count);
        Report();
        return read;
    }

    public override int Read(Span<byte> buffer)
    {
        int read = inner.Read(buffer);
        Report();
        return read;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private void Report()
    {
        long length = inner.Length;
        int percent = length <= 0 ? 100 : (int)(inner.Position * 100 / length);
        if (percent != _lastPercent)
        {
            _lastPercent = percent;
            progress?.Report(percent / 100.0);
        }
    }
}
