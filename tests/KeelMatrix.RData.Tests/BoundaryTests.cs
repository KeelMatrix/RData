using Xunit;
using static KeelMatrix.RData.Tests.Wire;

namespace KeelMatrix.RData.Tests;

public class BoundaryTests
{
    [Fact]
    public void ExactInclusiveBudgetsApplyToMetadataAndElements()
    {
        byte[] file = Rds(Attr(Ints(1), ("names", Strings("a"))));
        // Root, attribute cell, symbol, symbol text, names vector, label, list terminator.
        Assert.IsType<RIntegerVector>(Read(file, new(file.Length, file.Length, 2, 7, 4, 5, 6, 1)));
        foreach (var options in new RDataReadOptions[] {
            new(maxInputBytes: file.Length - 1), new(maxDecodedBytes: file.Length - 1), new(maxVectorElements: 1),
            new(maxNodes: 6), new(maxDepth: 3), new(maxStringBytes: 4), new(maxTotalStringBytes: 5), new(maxAttributes: 0) })
            Fails(RDataError.LimitExceeded, file, options);

        var seq = Rds(Alt("compact_intseq", 13, Ints(20, 1, 1)), 3);
        Assert.Equal(20, Assert.IsType<RIntegerVector>(Read(seq, new(maxVectorElements: 24))).Length);
        Fails(RDataError.LimitExceeded, seq, new(maxVectorElements: 23));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RDataReadOptions(maxDepth: 65));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RDataReadOptions(maxInputBytes: -1));
    }

    [Fact]
    public void RejectedDeclarationsDoNotAllocateProportionalStorage()
    {
        RDataReadOptions options = new(maxVectorElements: 7);
        foreach (int type in new[] { 10, 13, 14, 16, 19 })
        {
            foreach (int count in new[] { 8, 10_000_000, int.MaxValue })
            {
                byte[] data = Rds(Join(I(type), I(count)));
                long before = GC.GetAllocatedBytesForCurrentThread();
                Fails(RDataError.LimitExceeded, data, options);
                Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 131072);
            }
        }
        foreach (var record in new[] { Join(I(14), I(2_000_000)), Join(I(16), I(1), I(9), I(1_000_000)) })
        {
            var file = Rds(record);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Fails(RDataError.InvalidFormat, file);
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 131072);
        }
        Fails(RDataError.LimitExceeded, Rds(Join(I(14), I(-1), W(1UL << 32))));
        Fails(RDataError.InvalidFormat, Rds(Join(I(13), I(-2))));
        Fails(RDataError.LimitExceeded, Rds(Join(I(16), I(1), I(9), I(50_000_000))));
        Fails(RDataError.LimitExceeded, Rds(Join(I(14), I(2_000_000))), new(maxDecodedBytes: 40));
        byte[] nested = I(254);
        for (int i = 0; i < 65; i++) nested = List(nested);
        Fails(RDataError.LimitExceeded, Rds(nested));
    }

    [Fact]
    public void RequiresIntactGzipMembersAndOneDecodedRoot()
    {
        byte[] original = Rds(Ints(7));
        byte[] member = Gzip(original);
        Assert.IsType<RIntegerVector>(Read(member, new(member.Length, original.Length)));
        Fails(RDataError.LimitExceeded, member, new(maxInputBytes: member.Length - 1));
        Fails(RDataError.LimitExceeded, member, new(maxDecodedBytes: original.Length - 1));
        foreach (int missing in new[] { 1, 4, 8 }) Fails(RDataError.InvalidFormat, member[..^missing]);
        foreach (int pos in new[] { 1, 5, 8 })
        {
            var bad = member.ToArray();
            bad[^pos] ^= 17;
            Fails(RDataError.InvalidFormat, bad);
        }
        foreach (byte[] trailer in new byte[][] { [0xee, 0xab], [0x1f, 0xab], [0x1f, 0x8b, 0] })
            Assert.IsType<RIntegerVector>(Read(Join(member, trailer)));
        foreach (byte[] partial in new byte[][] { [0x1f], [0x1f, 0x8b, 8] })
            Fails(RDataError.InvalidFormat, Join(member, partial));
        Fails(RDataError.TrailingDecodedData, Join(original, [0]));
        Fails(RDataError.TrailingDecodedData, Join(member, Gzip([0])));
        var longTrailingMember = Gzip(new byte[32768]);
        Fails(RDataError.InvalidFormat, Join(member, longTrailingMember[..^1]));
        var split = Join(Gzip(original[..8]), Gzip(original[8..]));
        Assert.IsType<RIntegerVector>(Read(split));
        Fails(RDataError.InvalidFormat, split[..^1]);
        Fails(RDataError.LimitExceeded, split, new(maxDecodedBytes: original.Length - 1));
    }

    [Fact]
    public void TruncatedPrefixesFailWithoutPartialValues()
    {
        var file = File.ReadAllBytes(ProducerTests.Fixture("observations-v3-plain.rds"));
        for (int length = 0; length < file.Length; length++)
            Assert.Throws<RDataException>(() => Read(file[..length]));
    }

    [Theory]
    [InlineData(1023)]
    [InlineData(1024)]
    [InlineData(1025)]
    [InlineData(8193)]
    public void PreservesValuesAcrossReadAndAllocationBlocks(int length)
    {
        var input = Enumerable.Range(-length, length).ToArray();
        var vector = Assert.IsType<RIntegerVector>(Read(Rds(Ints(input))));
        Assert.Equal(input.Select(x => (int?)x), Enumerable.Range(0, length).Select(i => vector[i]));
        string label = new('a', length);
        var text = Assert.IsType<RStringVector>(Read(Rds(Strings(label))));
        Assert.Equal(label, text[0]);
    }

    [Fact]
    public void BoundedMutationsEitherParseOrProduceAFileError()
    {
        var random = new Random(421);
        var source = File.ReadAllBytes(ProducerTests.Fixture("observations-v3-plain.rds"));
        var limits = new RDataReadOptions(maxInputBytes: 4096, maxDecodedBytes: 4096,
            maxNodes: 128, maxVectorElements: 128, maxStringBytes: 64);
        for (int i = 0; i < 512; i++)
        {
            var data = source.ToArray();
            data[random.Next(data.Length)] ^= (byte)(1 << random.Next(8));
            var failure = Record.Exception(() => Read(data, limits));
            if (failure != null) Assert.IsType<RDataException>(failure);
        }
    }

    [Fact]
    public void OptInLimitsNeverExceedDefaults()
    {
        var defaults = new[] { 268435456, 536870912, 16777216, 1000000, 64, 1048576, 67108864, 32 };
        for (int i = 0; i < defaults.Length; i++)
        {
            var limits = defaults.ToArray();
            limits[i]++;
            Assert.Throws<ArgumentOutOfRangeException>(() => new RDataReadOptions(limits[0], limits[1], limits[2],
                limits[3], limits[4], limits[5], limits[6], limits[7]));
        }
    }
}
