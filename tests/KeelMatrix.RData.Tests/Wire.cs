using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace KeelMatrix.RData.Tests;

// Test records use the published R serialization codes. R-produced fixtures cover the writer's ordinary encodings.
internal static class Wire
{
    internal static byte[] Join(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
    internal static byte[] I(int n)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, n);
        return bytes;
    }
    internal static byte[] W(ulong n)
    {
        byte[] bytes = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, n);
        return bytes;
    }
    internal static byte[] Ch(string s) => Ch(Encoding.UTF8.GetBytes(s), 8);
    internal static byte[] Ch(byte[] bytes, int encoding) => Join(I(9 | (encoding << 12)), I(bytes.Length), bytes);
    internal static byte[] Sym(string name) => Join(I(1), Ch(name));
    internal static byte[] Ints(params int[] a) => Join(I(13), I(a.Length), Join(a.Select(I).ToArray()));
    internal static byte[] Reals(params double[] a) => Join(I(14), I(a.Length), Join(a.Select(v => W(BitConverter.DoubleToUInt64Bits(v))).ToArray()));
    internal static byte[] Strings(params string[] a) => Join(I(16), I(a.Length), Join(a.Select(Ch).ToArray()));
    internal static byte[] List(params byte[][] a) => Join(I(19), I(a.Length), Join(a));
    internal static byte[] Attr(byte[] data, params (string key, byte[] value)[] attrs) =>
        Join(I(BinaryPrimitives.ReadInt32BigEndian(data) | 512), data[4..], Bindings(attrs));
    internal static byte[] Bindings(params (string key, byte[] value)[] attrs) =>
        Join(Join(attrs.Select(p => Join(I(1026), Sym(p.key), p.value)).ToArray()), I(254));
    internal static byte[] Rds(byte[] value, int version = 2, string native = "UTF-8") =>
        Join("X\n"u8.ToArray(), I(version), I(0x40602), I(0x30500), version == 3 ? Join(I(native.Length), Encoding.ASCII.GetBytes(native)) : [], value);
    internal static byte[] Alt(string kind, int type, byte[] state, string package = "base") =>
        Join(I(238), I(2), Sym(kind), I(2), Sym(package), I(2), Ints(type), I(254), state, I(254));
    internal static byte[] Gzip(byte[] bytes)
    {
        using var destination = new MemoryStream();
        using (var gzip = new GZipStream(destination, CompressionLevel.SmallestSize, true)) gzip.Write(bytes);
        return destination.ToArray();
    }
    internal static RValue Read(byte[] bytes, RDataReadOptions? options = null) =>
        RDataReader.ReadRds(new MemoryStream(bytes), options);
    internal static RDataException Fails(RDataError error, byte[] bytes, RDataReadOptions? options = null)
    {
        var failure = Assert.Throws<RDataException>(() => Read(bytes, options));
        Assert.Equal(error, failure.Error);
        return failure;
    }
}
