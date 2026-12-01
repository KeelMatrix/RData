namespace KeelMatrix.RData;

/// <summary>An owned value from an admitted R file.</summary>
public abstract class RValue
{
    internal RValue() { }
}

/// <summary>The R NULL value.</summary>
public sealed class RNull : RValue
{
    internal static readonly RNull Instance = new();
    private RNull() { }
}

/// <summary>An ordered vector with optional element names.</summary>
public abstract class RVector : RValue
{
    internal RVector(int length, IReadOnlyList<string?>? names)
    {
        Length = length;
        Names = names;
    }

    /// <summary>Gets the number of elements.</summary>
    public int Length { get; }
    /// <summary>Gets optional element names, including empty or missing names.</summary>
    public IReadOnlyList<string?>? Names { get; }
    /// <summary>Tests the R missing-value marker at a zero-based index.</summary>
    public abstract bool IsMissing(int index);
}

/// <summary>An R integer vector.</summary>
public sealed class RIntegerVector : RVector
{
    private readonly int[] words;
    internal RIntegerVector(int[] words, IReadOnlyList<string?>? names) : base(words.Length, names) => this.words = words;
    /// <summary>Gets an element, or null for NA.</summary>
    public int? this[int index] => words[index] == int.MinValue ? null : words[index];
    /// <inheritdoc/>
    public override bool IsMissing(int index) => this[index] is null;
}

/// <summary>An R logical vector.</summary>
public sealed class RLogicalVector : RVector
{
    private readonly int[] words;
    internal RLogicalVector(int[] words, IReadOnlyList<string?>? names) : base(words.Length, names) => this.words = words;
    /// <summary>Gets an element, or null for NA.</summary>
    public bool? this[int index] => words[index] == int.MinValue ? null : words[index] == 1;
    /// <inheritdoc/>
    public override bool IsMissing(int index) => this[index] is null;
}

/// <summary>An R character vector.</summary>
public sealed class RStringVector : RVector
{
    private readonly string?[] words;
    internal RStringVector(string?[] words, IReadOnlyList<string?>? names) : base(words.Length, names) => this.words = words;
    /// <summary>Gets an element, or null for NA.</summary>
    public string? this[int index] => words[index];
    /// <inheritdoc/>
    public override bool IsMissing(int index) => this[index] is null;
}

/// <summary>A double vector retaining all 64 bits of each R value.</summary>
public sealed class RDoubleVector : RVector
{
    private readonly ulong[] words;
    internal RDoubleVector(ulong[] words, IReadOnlyList<string?>? names) : base(words.Length, names) => this.words = words;
    /// <summary>Gets a double at the specified zero-based index.</summary>
    public double this[int index] => BitConverter.Int64BitsToDouble(unchecked((long)words[index]));
    /// <summary>Gets the original IEEE 754 binary64 word.</summary>
    public ulong GetRawBits(int index) => words[index];
    /// <inheritdoc/>
    public override bool IsMissing(int index) => (words[index] & 0x7ff00000ffffffffUL) == 0x7ff00000000007a2UL;
}

/// <summary>A categorical vector with one-based level codes.</summary>
public sealed class RFactorVector : RVector
{
    private readonly RIntegerVector codes;
    internal RFactorVector(RIntegerVector codes, string?[] levels, bool ordered) : base(codes.Length, codes.Names)
    {
        this.codes = codes;
        Levels = new OwnedList<string?>(levels);
        IsOrdered = ordered;
    }
    /// <summary>Gets the one-based code, or null for a missing code.</summary>
    public int? this[int index] => codes[index];
    /// <summary>Gets the level labels in code order. A level itself can be NA.</summary>
    public IReadOnlyList<string?> Levels { get; }
    /// <summary>Indicates an ordered factor.</summary>
    public bool IsOrdered { get; }
    /// <inheritdoc/>
    public override bool IsMissing(int index) => codes.IsMissing(index);
}

/// <summary>A Date or POSIXct vector retaining its original numeric representation.</summary>
public sealed class RTemporalVector : RVector
{
    internal RTemporalVector(RVector storage, string[] classes, string[]? zone) : base(storage.Length, storage.Names)
    {
        Storage = storage;
        Classes = new OwnedList<string>(classes);
        TimeZone = zone is null ? null : new OwnedList<string>(zone);
    }
    /// <summary>Gets the raw integer or double storage.</summary>
    public RVector Storage { get; }
    /// <summary>Gets the R class strings in their original order.</summary>
    public IReadOnlyList<string> Classes { get; }
    /// <summary>Gets the time-zone string from the tzone attribute when present.</summary>
    public IReadOnlyList<string>? TimeZone { get; }
    /// <inheritdoc/>
    public override bool IsMissing(int index) => Storage.IsMissing(index);
}
