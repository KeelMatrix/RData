using Xunit;
using static KeelMatrix.RData.Tests.Wire;

namespace KeelMatrix.RData.Tests;

public class StreamTests
{
    private sealed class Forward(byte[] bytes, Action<int>? onRead = null) : MemoryStream(bytes)
    {
        internal int Reads { get; private set; }
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count)
        {
            onRead?.Invoke(++Reads);
            return base.Read(buffer, offset, Math.Min(count, 3));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadsForwardLeavesOwnershipAndPropagatesCancellationAndIo(bool compressed)
    {
        byte[] file = Rds(Ints(7));
        if (compressed) file = Gzip(file);
        using var good = new Forward(file);
        Assert.IsType<RIntegerVector>(RDataReader.ReadRds(good));
        Assert.True(good.CanRead);
        using var prefixed = new MemoryStream(Join([88, 99], file)) { Position = 2 };
        Assert.IsType<RIntegerVector>(RDataReader.ReadRds(prefixed));
        using var bad = new Forward(file[..5]);
        Assert.Throws<RDataException>(() => RDataReader.ReadRds(bad));
        Assert.True(bad.CanRead);
        using var cts = new CancellationTokenSource();
        using var mid = new Forward(file, i => { if (i == 4) cts.Cancel(); });
        Assert.Throws<OperationCanceledException>(() => RDataReader.ReadRds(mid, cancellationToken: cts.Token));
        Assert.True(mid.CanRead);
        using var start = new Forward(file);
        Assert.Throws<OperationCanceledException>(() => RDataReader.ReadRds(start, cancellationToken: cts.Token));
        Assert.Equal(0, start.Reads);
        foreach (var error in new IOException[] { new IOException(), new EndOfStreamException() })
        {
            using var broken = new Forward(file, i => { if (i == 4) throw error; });
            Assert.Same(error, Record.Exception(() => RDataReader.ReadRds(broken)));
            Assert.True(broken.CanRead);
        }
    }

    [Fact]
    public void SignalsOnlyAfterWholeEligibleReadsAndIgnoresFailureToDeliver()
    {
        int calls = 0;
        object Run(byte[] bytes, bool workspace = false, CancellationToken token = default) =>
            RDataReader.Read(new MemoryStream(bytes), null, token, workspace, () => { Interlocked.Increment(ref calls); throw new IOException(); });
        var data = Rds(Ints(1));
        Assert.IsType<RNull>(Run(Rds(I(254))));
        Assert.Empty(Assert.IsType<RDataDocument>(Run(Join("RDX2\n"u8.ToArray(), Rds(I(254))), true)).Objects);
        Assert.Throws<RDataException>(() => Run(Join(data, [0])));
        Assert.Throws<OperationCanceledException>(() => Run(data, token: new CancellationToken(true)));
        Assert.Equal(0, calls);
        Parallel.For(0, 24, _ => Assert.IsType<RIntegerVector>(Run(data)));
        Run(Join("RDX2\n"u8.ToArray(), Rds(Bindings(("x", I(254))))), true);
        Run(Rds(Attr(List(Ints()), ("names", Strings("x")), ("class", Strings("data.frame")), ("row.names", Ints()))));
        Assert.Equal(26, calls);
    }
}
