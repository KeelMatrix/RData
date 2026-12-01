using System.Text;

namespace KeelMatrix.RData;

internal enum Sexp { Null = 0, Symbol = 1, Pair = 2, Char = 9, Logical = 10, Integer = 13, Real = 14, String = 16, List = 19, Altrep = 238, Nil = 254, Reference = 255 }

internal sealed class Node(Sexp type, object? data, int offset, Sexp? wireType = null)
{
    internal Sexp Type { get; } = type;
    internal object? Data { get; } = data;
    internal int Offset { get; } = offset;
    internal Dictionary<string, Node>? Attributes { get; set; }
    internal RDataException Error(RDataError category = RDataError.InvalidFormat) => new(category, Offset, (int)(wireType ?? Type));
}

internal sealed partial class Parser(Xdr x, RDataReadOptions limits, CancellationToken token)
{
    private const int HasAttributes = 512, HasTag = 1024;
    private readonly List<string> symbols = new();
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly Encoding Latin1 = Encoding.GetEncoding(28591);
    private static readonly Encoding Ascii = Encoding.GetEncoding(20127, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    private Encoding native = Ascii;
    private int version, nodes, elements, strings;

    internal void Header(bool workspace)
    {
        int first = x.Byte();
        int containerVersion = 0;
        if (workspace)
        {
            if (first != 'R' || x.Byte() != 'D' || x.Byte() != 'X') throw x.Error(RDataError.UnsupportedFormat);
            containerVersion = x.Byte() - '0';
            if (containerVersion is not (2 or 3)) throw x.Error(RDataError.UnsupportedFormat);
            int end = x.Byte();
            if (end == '\r') end = x.Byte();
            if (end != '\n') throw x.Error(RDataError.InvalidFormat);
            first = x.Byte();
        }
        if (first != 'X' || x.Byte() != '\n') throw x.Error(RDataError.UnsupportedFormat);
        version = x.Int();
        if (version is not (2 or 3)) throw x.Error(RDataError.UnsupportedFormat);
        if (workspace && version != containerVersion) throw x.Error(RDataError.InvalidFormat);
        int writer = x.Int(), minimum = x.Int();
        if (writer < 0 || minimum < 0 || minimum > writer) throw x.Error(RDataError.InvalidFormat);
        if (version == 3)
        {
            string encoding = Decode(EncodedBytes(x.Int()), Ascii);
            native = encoding.ToUpperInvariant() switch
            {
                "UTF-8" or "UTF8" or "CSUTF8" => Utf8,
                "ASCII" or "US-ASCII" or "USASCII" or "ANSI_X3.4-1968" or "ANSI_X3.4-1986" or "ISO_646.IRV:1991"
                    or "ISO-IR-6" or "ISO646-US" or "US" or "IBM367" or "CP367" or "CSASCII" => Ascii,
                "ISO-8859-1" or "ISO8859-1" or "ISO_8859-1" or "LATIN-1" or "LATIN1" or "ISO_8859-1:1987"
                    or "ISO-IR-100" or "L1" or "IBM819" or "CP819" or "CSISOLATIN1" => Latin1,
                _ => throw x.Error(RDataError.UnsupportedEncoding)
            };
        }
    }

    internal RValue Value() => Project(Read(1));

    internal RDataDocument Workspace()
    {
        List<RNamedObject> values = new();
        int flags;
        while (!IsNil(flags = Flags(1)))
        {
            Pair(flags, tagged: true);
            string name = Symbol(2);
            values.Add(new RNamedObject(name, Project(Read(2, Sexp.Pair))));
        }
        return new RDataDocument(values.ToArray());
    }

    private static Sexp Kind(int flags) => (Sexp)(flags & 255);
    private static bool IsNil(int flags) => flags == (int)Sexp.Nil;

    private int Flags(int depth, Sexp? parent = null)
    {
        token.ThrowIfCancellationRequested();
        x.Type = (int?)parent;
        if (depth > limits.MaxDepth) throw x.Limit(nameof(limits.MaxDepth));
        if (nodes >= limits.MaxNodes) throw x.Limit(nameof(limits.MaxNodes));
        nodes++;
        int flags = x.Int();
        x.Type = (int)Kind(flags);
        return flags;
    }

    private void Pair(int flags, bool tagged)
    {
        if (Kind(flags) == Sexp.Reference) throw x.Error(RDataError.InvalidReference, (int)Sexp.Reference);
        if (flags != ((int)Sexp.Pair | (tagged ? HasTag : 0))) throw x.Error(RDataError.InvalidFormat, (int)Kind(flags));
    }

    private string Symbol(int depth)
    {
        int flags = Flags(depth, Sexp.Pair);
        if (Kind(flags) == Sexp.Reference)
        {
            int index = (int)((uint)flags >> 8);
            if (index == 0) index = x.Int();
            if (index < 1 || index > symbols.Count) throw x.Error(RDataError.InvalidReference, (int)Sexp.Reference);
            return symbols[index - 1];
        }
        if (flags != (int)Sexp.Symbol) throw x.Error(RDataError.InvalidFormat, (int)Kind(flags));
        string name = Character(depth + 1, Sexp.Symbol) ?? throw x.Error(RDataError.InvalidFormat);
        symbols.Add(name);
        return name;
    }

    private byte[] EncodedBytes(int length)
    {
        if (length < 0) throw x.Error(RDataError.InvalidFormat);
        if (length > limits.MaxStringBytes) throw x.Limit(nameof(limits.MaxStringBytes));
        if (length > limits.MaxTotalStringBytes - strings) throw x.Limit(nameof(limits.MaxTotalStringBytes));
        strings += length;
        return x.Bytes(length);
    }

    private string Decode(byte[] bytes, Encoding encoding)
    {
        try { return encoding.GetString(bytes); }
        catch (DecoderFallbackException) { throw x.Error(RDataError.InvalidFormat); }
    }

    private string? Character(int depth, Sexp parent)
    {
        int flags = Flags(depth, parent);
        if (Kind(flags) == Sexp.Reference) throw x.Error(RDataError.InvalidReference, (int)Sexp.Reference);
        if (Kind(flags) != Sexp.Char || (flags & (256 | HasAttributes | HasTag)) != 0) throw x.Error(RDataError.InvalidFormat);
        int marks = (flags >> 12) & (2 | 4 | 8 | 64);
        var encoding = marks switch
        {
            0 => native,
            4 => Latin1,
            8 => Utf8,
            64 => Ascii,
            _ => throw x.Error(RDataError.UnsupportedEncoding, (int)Sexp.Char)
        };
        int length = x.Int();
        if (length == -1) return null;
        byte[] bytes = EncodedBytes(length);
        if (Array.IndexOf(bytes, (byte)0) >= 0) throw x.Error(RDataError.InvalidFormat);
        if (version == 2 && marks == 0 && Array.Exists(bytes, b => b >= 128))
            throw x.Error(RDataError.UnsupportedEncoding, (int)Sexp.Char);
        return Decode(bytes, encoding);
    }

    private int Count(int width, int? childDepth = null)
    {
        int count = x.Int();
        if (count == -1)
        {
            ulong longLength = x.Word();
            if (longLength > int.MaxValue) throw x.Limit(nameof(limits.MaxVectorElements));
            count = (int)longLength;
        }
        if (count < 0) throw x.Error(RDataError.InvalidFormat);
        Charge(count);
        if (childDepth.HasValue && count > 0)
        {
            if (childDepth > limits.MaxDepth) throw x.Limit(nameof(limits.MaxDepth));
            if (count > limits.MaxNodes - nodes) throw x.Limit(nameof(limits.MaxNodes));
        }
        x.RequireBytes((long)count * width);
        return count;
    }

    private void Charge(int count)
    {
        if (count > limits.MaxVectorElements - elements) throw x.Limit(nameof(limits.MaxVectorElements));
        elements += count;
    }

    private void CheckInterval(int i)
    {
        if ((i & 1023) == 0) token.ThrowIfCancellationRequested();
    }

    private T[] Items<T>(int count, Func<T> read)
    {
        // On a nonseekable stream a legal declaration can still precede a truncated body.
        // Grow only as input arrives; a short record must not reserve its entire declaration.
        const int blockSize = 1024;
        if (count <= blockSize)
        {
            T[] values = new T[count];
            for (int i = 0; i < count; i++) values[i] = read();
            return values;
        }
        var blocks = new List<T[]>();
        for (int offset = 0; offset < count; offset += blockSize)
        {
            token.ThrowIfCancellationRequested();
            T[] block = new T[Math.Min(blockSize, count - offset)];
            for (int i = 0; i < block.Length; i++) block[i] = read();
            blocks.Add(block);
        }
        var result = new T[count];
        int destination = 0;
        foreach (var block in blocks)
        {
            token.ThrowIfCancellationRequested();
            Array.Copy(block, 0, result, destination, block.Length);
            destination += block.Length;
        }
        return result;
    }

    private Node Read(int depth, Sexp? parent = null)
    {
        int offset = x.Offset;
        int flags = Flags(depth, parent);
        var kind = Kind(flags);
        if (IsNil(flags)) return new Node(Sexp.Null, null, offset);
        if (kind == Sexp.Null || kind == Sexp.Nil) throw x.Error(RDataError.InvalidFormat);
        if (kind == Sexp.Reference) throw x.Error(RDataError.InvalidReference, (int)kind);
        if ((flags & (1 << 16)) != 0) throw x.Error(RDataError.UnsupportedType, (int)kind);
        if ((flags & HasTag) != 0) throw x.Error(RDataError.InvalidFormat, (int)kind);
        if (kind == Sexp.Altrep)
        {
            if (version != 3) throw x.Error(RDataError.UnsupportedFormat);
            return AltRep(depth, offset);
        }

        object data;
        switch (kind)
        {
            case Sexp.Integer:
            case Sexp.Logical:
                data = Items(Count(4), () =>
                {
                    int value = x.Int();
                    if (kind == Sexp.Logical && value is not (0 or 1 or int.MinValue)) throw x.Error(RDataError.InvalidFormat, (int)kind);
                    return value;
                });
                break;
            case Sexp.Real:
                data = Items(Count(8), x.Word);
                break;
            case Sexp.String:
                data = Items(Count(4, depth + 1), () => Character(depth + 1, Sexp.String));
                break;
            case Sexp.List:
                data = Items(Count(4, depth + 1), () => Read(depth + 1, Sexp.List));
                break;
            default: throw x.Error(RDataError.UnsupportedType, (int)kind);
        }
        Node result = new(kind, data, offset);
        if ((flags & HasAttributes) != 0) result.Attributes = Attributes(depth + 1, kind);
        if ((flags & 256) != 0 && result.Attributes?.ContainsKey("class") != true) throw result.Error();
        return result;
    }

    private Dictionary<string, Node>? Attributes(int depth, Sexp owner)
    {
        Dictionary<string, Node>? attrs = null;
        int flags;
        while (!IsNil(flags = Flags(depth, owner)))
        {
            if ((attrs?.Count ?? 0) >= limits.MaxAttributes) throw x.Limit(nameof(limits.MaxAttributes), (int)owner);
            Pair(flags, tagged: true);
            string key = Symbol(depth + 1);
            if (key is not ("names" or "dim" or "dimnames" or "class" or "row.names" or "levels" or "tzone"))
                throw x.Error(RDataError.UnsupportedClass, (int)owner);
            attrs ??= new Dictionary<string, Node>(StringComparer.Ordinal);
            if (attrs.ContainsKey(key)) throw x.Error(RDataError.InvalidFormat, (int)owner);
            attrs.Add(key, Read(depth + 1, Sexp.Pair));
        }
        return attrs;
    }

    private Node AltRep(int depth, int offset)
    {
        // The identity is an untagged three-cell pairlist: constructor, package, base type.
        Pair(Flags(depth + 1, Sexp.Altrep), false);
        string constructor = Symbol(depth + 2);
        Pair(Flags(depth + 1, Sexp.Altrep), false);
        string package = Symbol(depth + 2);
        Pair(Flags(depth + 1, Sexp.Altrep), false);
        FixedState(depth + 2, Sexp.Integer, 1);
        int type = x.Int();
        if (!IsNil(Flags(depth + 1, Sexp.Altrep))) throw x.Error(RDataError.InvalidFormat);
        Sexp expected = constructor switch
        {
            "compact_intseq" or "wrap_integer" => Sexp.Integer,
            "compact_realseq" or "wrap_real" => Sexp.Real,
            "wrap_logical" => Sexp.Logical,
            "wrap_string" => Sexp.String,
            _ => throw x.Error(RDataError.UnsupportedType, (int)Sexp.Altrep)
        };
        if (package != "base" || type != (int)expected) throw x.Error(RDataError.UnsupportedType, (int)Sexp.Altrep);

        object storage;
        if (constructor.StartsWith("wrap_", StringComparison.Ordinal))
        {
            Pair(Flags(depth + 1, Sexp.Altrep), false);
            Node inner = Read(depth + 2, Sexp.Pair);
            if (inner.Type != expected) throw inner.Error(RDataError.UnsupportedType);
            // R restores the wrapper's own attributes. Validate the stored value before discarding its metadata.
            if (inner.Attributes != null) Project(inner);
            FixedState(depth + 2, Sexp.Integer, 2);
            x.Int(); // Sortedness and NA hints do not change the stored values.
            x.Int();
            storage = inner.Data!;
        }
        else storage = Sequence(expected, depth + 1);
        return new Node(expected, storage, offset, Sexp.Altrep) { Attributes = Attributes(depth + 1, Sexp.Altrep) };
    }

    private Sexp FixedState(int depth, Sexp kind, int length, Sexp? alternative = null)
    {
        int flags = Flags(depth, Sexp.Altrep);
        if (Kind(flags) == Sexp.Reference) throw x.Error(RDataError.InvalidReference);
        if (flags != (int)kind && (!alternative.HasValue || flags != (int)alternative.Value))
            throw x.Error(RDataError.InvalidFormat, (int)Kind(flags));
        if (x.Int() != length) throw x.Error(RDataError.InvalidFormat, flags);
        Charge(length);
        x.RequireBytes(length * (Kind(flags) == Sexp.Real ? 8 : 4));
        return Kind(flags);
    }

    private object Sequence(Sexp expected, int depth)
    {
        Sexp kind = FixedState(depth, Sexp.Real, 3, expected == Sexp.Integer ? Sexp.Integer : null);
        double Field() => kind == Sexp.Integer ? x.Int() : Number(x.Word());
        double count = Field(), start = Field(), step = Field();
        if (double.IsInfinity(count) || !(count >= 0 && count == Math.Truncate(count)) || step is not (1 or -1) ||
            double.IsNaN(start) || double.IsInfinity(start)) throw x.Error(RDataError.InvalidFormat, (int)Sexp.Altrep);
        if (count > limits.MaxVectorElements - elements) throw x.Limit(nameof(limits.MaxVectorElements), (int)Sexp.Altrep);
        int n = (int)count;
        Charge(n);
        if (expected == Sexp.Real)
        {
            ulong[] data = new ulong[n];
            for (int i = 0; i < n; i++) { CheckInterval(i); data[i] = (ulong)BitConverter.DoubleToInt64Bits(start + i * step); }
            return data;
        }
        double end = start + Math.Max(0, n - 1) * step;
        if (start != Math.Truncate(start) || start <= int.MinValue || start > int.MaxValue || end <= int.MinValue || end > int.MaxValue)
            throw x.Error(RDataError.InvalidFormat, (int)Sexp.Altrep);
        int[] result = new int[n];
        for (int i = 0; i < n; i++) { CheckInterval(i); result[i] = (int)start + i * (int)step; }
        return result;
    }

    private static double Number(ulong word) => BitConverter.Int64BitsToDouble(unchecked((long)word));
    private static T Plain<T>(Node node, Sexp expected) where T : class =>
        node.Type == expected && node.Attributes is null && node.Data is T value ? value : throw node.Error();
}
