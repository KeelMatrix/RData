using System.Runtime.ExceptionServices;
using KeelMatrix.Telemetry;

namespace KeelMatrix.RData;

/// <summary>Reads a single finite R serialization stream, starting at its current position.</summary>
public static class RDataReader
{
    private static readonly Lazy<Client> Signals = new(() => new Client("rdata", typeof(RDataReader)));
    private static readonly RDataReadOptions Defaults = new();

    /// <summary>Reads one data-only RDS value. Leaves input open, including on failure.</summary>
    /// <param name="input">A readable, finite stream at the start of the file. The caller retains ownership.</param>
    /// <param name="options">Optional lower ceilings. Defaults are 256 MiB input, 512 MiB decoded, 16,777,216 elements,
    /// 1,000,000 nodes, depth 64, 1 MiB per string, 64 MiB of strings and 32 attributes per object.</param>
    /// <param name="cancellationToken">Checked before reading and during decoding. A blocking stream read must return first.</param>
    /// <remarks>A completed non-NULL value is eligible for best-effort shared activation and heartbeat signals.
    /// Set KEELMATRIX_NO_TELEMETRY=1 to opt out.</remarks>
    /// <exception cref="RDataException">Unsupported or malformed data, extra decoded data or a named resource limit.</exception>
    /// <exception cref="ArgumentNullException">The input is null.</exception>
    /// <exception cref="ArgumentException">The input is unreadable.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    /// <exception cref="IOException">The caller's stream reported an I/O error.</exception>
    public static RValue ReadRds(Stream input, RDataReadOptions? options = null, CancellationToken cancellationToken = default) =>
        (RValue)Read(input, options, cancellationToken, false, Signal);

    /// <summary>Reads all named bindings from one RData workspace. Leaves input open.</summary>
    /// <param name="input">A readable, finite stream at the start of the file. The caller retains ownership.</param>
    /// <param name="options">Optional lower ceilings. Defaults are 256 MiB input, 512 MiB decoded, 16,777,216 elements,
    /// 1,000,000 nodes, depth 64, 1 MiB per string, 64 MiB of strings and 32 attributes per object.</param>
    /// <param name="cancellationToken">Checked before reading and during decoding. A blocking stream read must return first.</param>
    /// <remarks>A completed nonempty workspace is eligible for best-effort shared activation and heartbeat signals.
    /// Set KEELMATRIX_NO_TELEMETRY=1 to opt out.</remarks>
    /// <exception cref="RDataException">Unsupported or malformed data, extra decoded data or a named resource limit.</exception>
    /// <exception cref="ArgumentNullException">The input is null.</exception>
    /// <exception cref="ArgumentException">The input is unreadable.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    /// <exception cref="IOException">The caller's stream reported an I/O error.</exception>
    public static RDataDocument ReadRData(Stream input, RDataReadOptions? options = null, CancellationToken cancellationToken = default) =>
        (RDataDocument)Read(input, options, cancellationToken, true, Signal);

    private static void Signal()
    {
        var client = Signals.Value;
        client.TrackActivation();
        client.TrackHeartbeat();
    }

    internal static object Read(Stream input, RDataReadOptions? options, CancellationToken token, bool workspace, Action signal)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (!input.CanRead) throw new ArgumentException("Input must be readable.", nameof(input));
        token.ThrowIfCancellationRequested();
        options ??= Defaults;
        var source = new InputStream(input, options.MaxInputBytes, token);
        Xdr? reader = null;
        try
        {
            bool compressed = source.PeekGzip();
            using var gzip = compressed ? new GzipMembers(source) { IsStreamOwner = false } : null;
            reader = new Xdr((Stream?)gzip ?? source, options, token, compressed);
            var parser = new Parser(reader, options, token);
            parser.Header(workspace);
            object result = workspace ? parser.Workspace() : parser.Value();
            reader.Type = null;
            reader.Finish();
            token.ThrowIfCancellationRequested();
            if (result is not RNull && !(result is RDataDocument document && document.Objects.Count == 0))
            {
                // Analytics availability is independent of reading the file.
                try { signal(); }
                catch (Exception) { }
            }
            return result;
        }
        catch (RDataException e) when (!e.DecodedOffset.HasValue && reader != null)
        {
            throw e.Limit is null ? reader.Error(e.Error, e.TypeIdentifier) : reader.Limit(e.Limit, e.TypeIdentifier);
        }
        catch (CallerEndOfStream e)
        {
            e.Original.Throw();
            throw;
        }
        catch (Exception e) when (e is ICSharpCode.SharpZipLib.SharpZipBaseException or EndOfStreamException)
        {
            throw new RDataException(RDataError.InvalidFormat, reader?.Offset, reader?.Type);
        }
    }
}

// Preserve an EOF exception thrown by the caller even if the gzip reader tolerates an incomplete header.
internal sealed class CallerEndOfStream(EndOfStreamException error) : IOException
{
    internal ExceptionDispatchInfo Original { get; } = ExceptionDispatchInfo.Capture(error);
}

internal sealed class InputStream(Stream input, int limit, CancellationToken token) : Stream
{
    private readonly byte[] prefix = new byte[2];
    private int count, replay, prefixLength;

    internal bool PeekGzip()
    {
        while (prefixLength < prefix.Length)
        {
            int n = PhysicalRead(prefix, prefixLength, prefix.Length - prefixLength);
            if (n == 0) break;
            prefixLength += n;
        }
        return prefixLength == 2 && prefix[0] == 0x1f && prefix[1] == 0x8b;
    }

    private int PhysicalRead(byte[] buffer, int offset, int length)
    {
        token.ThrowIfCancellationRequested();
        int read;
        try { read = input.Read(buffer, offset, Math.Min(length, Math.Min(8192, limit - count + 1))); }
        catch (EndOfStreamException e) { throw new CallerEndOfStream(e); }
        if (read > limit - count) throw new RDataException(RDataError.LimitExceeded, limit: nameof(RDataReadOptions.MaxInputBytes));
        count += read;
        token.ThrowIfCancellationRequested();
        return read;
    }

    public override int Read(byte[] buffer, int offset, int length)
    {
        if (replay == prefixLength) return PhysicalRead(buffer, offset, length);
        int n = Math.Min(length, prefixLength - replay);
        Array.Copy(prefix, replay, buffer, offset, n);
        replay += n;
        return n;
    }
    public override bool CanRead => true;
    public override bool CanWrite => false;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void Flush() { }
}
