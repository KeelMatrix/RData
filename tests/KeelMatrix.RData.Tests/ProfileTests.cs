using Xunit;
using static KeelMatrix.RData.Tests.Wire;

namespace KeelMatrix.RData.Tests;

public class ProfileTests
{
    [Fact]
    public void DoubleWordsSurviveWithoutCanonicalization()
    {
        ulong[] words = [0x7ff00000000007a2, 0x7ff80000000007a2, 0xfff80000000007a2, 0xfff00000000007a2,
            0x7ff8000000000000, 0x7ff0000000000000, 0xfff0000000000000, 0, 1UL << 63, 0x3ff00000000007a2];
        var d = Assert.IsType<RDoubleVector>(Read(Rds(Join(I(14), I(words.Length), Join(words.Select(W).ToArray())))));
        for (int i = 0; i < words.Length; i++)
        {
            Assert.Equal(words[i], d.GetRawBits(i));
            Assert.Equal(i < 4, d.IsMissing(i));
        }
    }

    [Theory]
    [InlineData("wrap_integer", 13)]
    [InlineData("wrap_real", 14)]
    [InlineData("wrap_logical", 10)]
    [InlineData("wrap_string", 16)]
    public void ChecksWrapperIdentityAndState(string kind, int type)
    {
        byte[] data = type == 16 ? Strings("x") : type == 14 ? Reals(42) : Join(I(type), I(1), I(1));
        byte[] state = Join(I(2), data, Ints(0, 0));
        Assert.Equal(1, Assert.IsAssignableFrom<RVector>(Read(Rds(Alt(kind, type, state), 3))).Length);
        Fails(RDataError.UnsupportedType, Rds(Alt(kind, type, state, "private-marker"), 3));
        Fails(RDataError.UnsupportedType, Rds(Alt(kind, 99, state), 3));
        Fails(RDataError.InvalidFormat, Rds(Alt(kind, type, Join(I(2), data, Ints(0))), 3));
    }

    [Theory]
    [InlineData(0, 5, -1)]
    [InlineData(1, 5, -1)]
    [InlineData(5, 5, -1)]
    [InlineData(4, -2, 1)]
    public void ExpandsBothCompactIntegerStatesAndRealSequences(int count, int start, int step)
    {
        foreach (var state in new[] { Ints(count, start, step), Reals(count, start, step) })
        {
            var v = Assert.IsType<RIntegerVector>(Read(Rds(Alt("compact_intseq", 13, state), 3)));
            Assert.Equal(count, v.Length);
            Assert.Equal(Enumerable.Range(0, count).Select(i => (int?)(start + i * step)), Enumerable.Range(0, count).Select(i => v[i]));
        }
        var r = Assert.IsType<RDoubleVector>(Read(Rds(Alt("compact_realseq", 14, Reals(count, start + .5, step)), 3)));
        Assert.Equal(count, r.Length);
        for (int i = 0; i < count; i++) Assert.Equal(start + .5 + i * step, r[i]);
    }

    [Theory]
    [InlineData(2, 2147483647, 1)]
    [InlineData(2, -2147483647, -1)]
    [InlineData(0, 0.5, 1)]
    [InlineData(1.5, 2, 1)]
    [InlineData(-1, 2, -1)]
    [InlineData(double.PositiveInfinity, 1, 1)]
    [InlineData(double.NaN, 1, -1)]
    [InlineData(1, 0, 2)]
    public void InvalidCompactState(double count, double start, double step) =>
        Fails(RDataError.InvalidFormat, Rds(Alt("compact_intseq", 13, Reals(count, start, step)), 3));

    [Theory]
    [InlineData("Utf8", "雪")]
    [InlineData("US-ASCII", "x")]
    [InlineData("iso-8859-1", "é")]
    [InlineData("latin1", "é")]
    public void UsesDeclaredNativeEncoding(string encoding, string expected)
    {
        byte[] bytes = expected == "é" ? [233] : System.Text.Encoding.UTF8.GetBytes(expected);
        var value = Assert.IsType<RStringVector>(Read(Rds(Join(I(16), I(1), Ch(bytes, 0)), 3, encoding)));
        Assert.Equal(expected, value[0]);
    }

    [Fact]
    public void RejectsUnknownOrInvalidTextAndSemanticProfiles()
    {
        byte[] BadString(int mark) => Join(I(16), I(1), Ch([255], mark));
        Fails(RDataError.UnsupportedEncoding, Rds(BadString(0)));
        Fails(RDataError.UnsupportedEncoding, Rds(BadString(2), 3));
        Fails(RDataError.InvalidFormat, Rds(BadString(8)));
        Fails(RDataError.InvalidFormat, Rds(BadString(64)));
        Fails(RDataError.UnsupportedEncoding, Rds(I(254), 3, "private-marker"));
        foreach (var key in new[] { "private-marker", "class" })
        {
            var e = Fails(RDataError.UnsupportedClass, Rds(Attr(Ints(1), (key, Strings("private-marker")))));
            Assert.NotNull(e.DecodedOffset);
            Assert.DoesNotContain("private-marker", e.ToString());
        }
        Fails(RDataError.InvalidFormat, Rds(Attr(Ints(1), ("names", Strings("a")), ("names", Strings("b")))));
        Fails(RDataError.InvalidFormat, Rds(Attr(Ints(1), ("dim", Ints(1, 2)))));
        Fails(RDataError.UnsupportedType, Rds(Attr(Ints(), ("dim", Ints(0, 3, 3)))));
        Fails(RDataError.InvalidFormat, Rds(Attr(Ints(2), ("levels", Strings("a")), ("class", Strings("factor")))));
        Fails(RDataError.InvalidFormat, Rds(Attr(List(Ints(1), Ints()), ("names", Strings("a", "b")),
            ("row.names", Ints(1)), ("class", Strings("data.frame")))));
        Fails(RDataError.InvalidFormat, Rds(Join(I(10), I(1), I(2))));
        Fails(RDataError.UnsupportedType, Rds(List(Ints(1))));
        Fails(RDataError.UnsupportedType, Rds(Alt("deferred_string", 16, Ints()), 3));
    }

    [Fact]
    public void PreservesNamesAndRejectsIncompleteOrUnsupportedWorkspaces()
    {
        var payload = Bindings(("", Ints()), ("a", I(254)), ("a", Strings("x")));
        foreach (var header in new[] { "RDX2\n", "RDX2\r\n" })
        {
            var doc = RDataReader.ReadRData(new MemoryStream(Join(System.Text.Encoding.ASCII.GetBytes(header), Rds(payload))));
            Assert.Equal(3, doc.Objects.Count);
            Assert.Equal("", doc.GetObject("").Name);
            Assert.Throws<InvalidOperationException>(() => doc.GetObject("a"));
        }
        byte[] header2 = "RDX2\n"u8.ToArray();
        foreach (var bad in new[] { Join(header2, Rds(Bindings(), 3)), Join(header2, Rds(Join(I(2), Ints(1), I(254)))),
                   Join(header2, Rds(Bindings(("good", Ints(42)), ("bad", I(3))))) })
            Assert.Throws<RDataException>(() => RDataReader.ReadRData(new MemoryStream(bad)));
        Fails(RDataError.UnsupportedFormat, Rds(I(254), 4));
        Fails(RDataError.UnsupportedFormat, "B\n"u8.ToArray());
        Fails(RDataError.InvalidFormat, [88]);
    }

    [Fact]
    public void FrameAndTemporalMetadataRemainTypedAndOrdered()
    {
        byte[] frame = Attr(List(Ints(2, 3), Ints(4, 5)), ("names", Strings("", "")),
            ("row.names", Ints(9, 11)), ("class", Strings("data.frame")));
        var result = Assert.IsType<RDataFrame>(Read(Rds(frame)));
        Assert.Equal(new[] { 9, 11 }, Assert.IsType<RIntegerRowNames>(result.RowNames).Labels);
        Assert.Throws<InvalidOperationException>(() => result.GetColumn(""));
        Assert.Throws<KeyNotFoundException>(() => result.GetColumn("missing"));
        var zeroColumns = Attr(List(), ("names", Strings()), ("row.names", Ints(int.MinValue, -3)), ("class", Strings("data.frame")));
        Assert.Equal(3, Assert.IsType<RDataFrame>(Read(Rds(zeroColumns))).RowCount);
        var date = Assert.IsType<RTemporalVector>(Read(Rds(Attr(Reals(0.5), ("class", Strings("Date"))))));
        Assert.Equal(0.5, Assert.IsType<RDoubleVector>(date.Storage)[0]);
        Fails(RDataError.InvalidFormat, Rds(Attr(Ints(1), ("levels", Strings("a", "a")), ("class", Strings("factor")))));
        Fails(RDataError.InvalidFormat, Rds(Attr(Reals(1), ("class", Strings("POSIXct", "POSIXt")), ("tzone", Strings("A", "B")))));
        Fails(RDataError.InvalidFormat, Rds(Attr(Ints(1), ("dim", Ints(1, 1)), ("dimnames", List(Strings("a"), Strings("a", "b"))))));
    }

    [Fact]
    public void ReferenceIdsMustIdentifyPreviouslyDecodedSymbols()
    {
        foreach (int index in new[] { 0, 2, -1 })
        {
            var first = Join(I(1026), I(255), I(index), Ints(0), I(254));
            var stream = new MemoryStream(Join("RDX2\n"u8.ToArray(), Rds(first)));
            Assert.Equal(RDataError.InvalidReference, Assert.Throws<RDataException>(() => RDataReader.ReadRData(stream)).Error);
        }
        var bindings = Join(I(1026), Sym("x"), Ints(1), I(1026), I(511), Ints(2), I(1026), I(255), I(1), Ints(3), I(254));
        Assert.Equal(3, RDataReader.ReadRData(new MemoryStream(Join("RDX2\n"u8.ToArray(), Rds(bindings)))).Objects.Count);
        Fails(RDataError.InvalidReference, Rds(Join(I(19), I(1), I(511))));
    }
}
