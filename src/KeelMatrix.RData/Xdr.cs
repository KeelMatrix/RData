namespace KeelMatrix.RData;

internal sealed class Xdr(Stream stream, RDataReadOptions options, CancellationToken token, bool compressed)
{
    private readonly byte[] buffer = new byte[8192];
    private readonly int ceiling = compressed ? options.MaxDecodedBytes : Math.Min(options.MaxInputBytes, options.MaxDecodedBytes);
    private int pos, used;
    internal int Offset { get; private set; }
    internal int? Type { get; set; }
    private string ByteLimit => !compressed && options.MaxInputBytes < options.MaxDecodedBytes
        ? nameof(options.MaxInputBytes) : nameof(options.MaxDecodedBytes);
    internal RDataException Limit(string resource, int? type = null) => new(RDataError.LimitExceeded, Offset, type ?? Type, resource);
    internal RDataException Error(RDataError error, int? type = null) => new(error, Offset, type ?? Type);

    internal void RequireBytes(long count)
    {
        if (count > ceiling - Offset) throw Limit(ByteLimit);
    }

    private bool Fill()
    {
        token.ThrowIfCancellationRequested();
        pos = 0;
        used = stream.Read(buffer, 0, Math.Min(buffer.Length, ceiling - Offset + 1));
        if (used > ceiling - Offset) throw Limit(ByteLimit);
        return used != 0;
    }

    internal int NextByte()
    {
        if (pos == used && !Fill()) return -1;
        Offset++;
        return buffer[pos++];
    }

    internal void Finish()
    {
        bool trailing = false;
        while (pos < used || Fill())
        {
            trailing = true;
            Offset += used - pos;
            pos = used;
        }
        if (trailing) throw Error(RDataError.TrailingDecodedData);
    }

    internal int Byte()
    {
        int value = NextByte();
        return value < 0 ? throw Error(RDataError.InvalidFormat) : value;
    }
    internal int Int() => unchecked((Byte() << 24) | (Byte() << 16) | (Byte() << 8) | Byte());
    internal ulong Word() => ((ulong)(uint)Int() << 32) | (uint)Int();

    internal byte[] Bytes(int count)
    {
        RequireBytes(count);
        // For a large declared string, let available bytes determine the allocation.
        using var chunks = count > buffer.Length ? new MemoryStream() : null;
        byte[]? result = chunks == null ? new byte[count] : null;
        int copied = 0;
        while (copied < count)
        {
            if (pos == used && !Fill()) throw Error(RDataError.InvalidFormat);
            int n = Math.Min(used - pos, count - copied);
            if (result != null) Buffer.BlockCopy(buffer, pos, result, copied, n);
            else chunks!.Write(buffer, pos, n);
            copied += n;
            Offset += n;
            pos += n;
        }
        return result ?? chunks!.ToArray();
    }
}
