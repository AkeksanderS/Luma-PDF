using System.IO;

namespace LumaPdf.Services;

// Limits the file extent even when the PDF writer seeks or changes its length.
internal sealed class BoundedWriteStream(Stream inner, long limit) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set { Check(value); inner.Position = value; } }
    private void Check(long value)
    {
        if (value < 0 || value > limit) throw new IOException("Размер результата пакета превышает лимит 128 МБ.");
    }
    private void CheckWrite(int count)
    {
        if (count < 0 || inner.Position > limit - count) throw new IOException("Размер результата пакета превышает лимит 128 МБ.");
    }
    public override void Flush() => inner.Flush();
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
    public override long Seek(long offset, SeekOrigin origin)
    {
        long target;
        try { target = checked((origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => Position, SeekOrigin.End => Length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) }) + offset); }
        catch (OverflowException) { throw new IOException("Размер результата пакета превышает лимит 128 МБ."); }
        Check(target);
        return inner.Seek(target, SeekOrigin.Begin);
    }
    public override void SetLength(long value) { Check(value); inner.SetLength(value); }
    public override void Write(byte[] buffer, int offset, int count) { CheckWrite(count); inner.Write(buffer, offset, count); }
    public override void Write(ReadOnlySpan<byte> buffer) { CheckWrite(buffer.Length); inner.Write(buffer); }
    public override void WriteByte(byte value) { CheckWrite(1); inner.WriteByte(value); }
}
