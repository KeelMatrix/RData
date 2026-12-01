namespace KeelMatrix.RData;

/// <summary>An R workspace in serialized binding order.</summary>
public sealed class RDataDocument
{
    internal RDataDocument(RNamedObject[] objects) => Objects = new OwnedList<RNamedObject>(objects);
    /// <summary>Gets every named binding, including duplicates.</summary>
    public IReadOnlyList<RNamedObject> Objects { get; }
    /// <summary>Finds an ordinal name. Throws on a missing or ambiguous match.</summary>
    public RNamedObject GetObject(string name) => Lookup.Find(Objects, name, x => x.Name);
}

/// <summary>A named workspace binding.</summary>
public sealed class RNamedObject
{
    internal RNamedObject(string name, RValue value) { Name = name; Value = value; }
    /// <summary>Gets the original name.</summary>
    public string Name { get; }
    /// <summary>Gets the decoded value.</summary>
    public RValue Value { get; }
}

/// <summary>A named data-frame column.</summary>
public sealed class RColumn
{
    internal RColumn(string name, RVector value) { Name = name; Value = value; }
    /// <summary>Gets the original name.</summary>
    public string Name { get; }
    /// <summary>Gets the decoded value.</summary>
    public RVector Value { get; }
}

internal static class Lookup
{
    internal static T Find<T>(IReadOnlyList<T> items, string name, Func<T, string> key) where T : class
    {
        if (name is null) throw new ArgumentNullException(nameof(name));
        T? match = null;
        foreach (var item in items)
        {
            if (!string.Equals(key(item), name, StringComparison.Ordinal)) continue;
            if (match is not null) throw new InvalidOperationException("The name is ambiguous.");
            match = item;
        }
        return match ?? throw new KeyNotFoundException("The name is absent.");
    }
}

/// <summary>A base data.frame with ordered columns and preserved row labels.</summary>
public sealed class RDataFrame : RValue
{
    internal RDataFrame(RColumn[] columns, RRowNames rows) { Columns = new OwnedList<RColumn>(columns); RowNames = rows; }
    /// <summary>Gets the number of rows, including in zero-column frames.</summary>
    public int RowCount => RowNames.Count;
    /// <summary>Gets the columns in serialized order. A zero-column frame can have absent or empty column names in R.</summary>
    public IReadOnlyList<RColumn> Columns { get; }
    /// <summary>Gets the original row-name representation.</summary>
    public RRowNames RowNames { get; }
    /// <summary>Finds a column by ordinal name. Throws on a missing or ambiguous match.</summary>
    public RColumn GetColumn(string name) => Lookup.Find(Columns, name, x => x.Name);
}

/// <summary>Row labels stored explicitly or as a compact count.</summary>
public abstract class RRowNames
{
    internal RRowNames(int count) => Count = count;
    /// <summary>Gets the represented row count.</summary>
    public int Count { get; }
}

/// <summary>Compact sequential row labels.</summary>
public sealed class RCompactRowNames : RRowNames
{
    internal RCompactRowNames(int count, bool automatic) : base(count) => IsAutomatic = automatic;
    /// <summary>Indicates the automatic (negative count) R representation.</summary>
    public bool IsAutomatic { get; }
}
/// <summary>Explicit integer row labels.</summary>
public sealed class RIntegerRowNames : RRowNames
{
    internal RIntegerRowNames(int[] labels) : base(labels.Length) => Labels = new OwnedList<int>(labels);
    /// <summary>Gets the labels in row order.</summary>
    public IReadOnlyList<int> Labels { get; }
}
/// <summary>Explicit string row labels.</summary>
public sealed class RStringRowNames : RRowNames
{
    internal RStringRowNames(string[] labels) : base(labels.Length) => Labels = new OwnedList<string>(labels);
    /// <summary>Gets the labels in row order.</summary>
    public IReadOnlyList<string> Labels { get; }
}

/// <summary>A two-dimensional dense atomic matrix.</summary>
public sealed class RMatrix : RValue
{
    internal RMatrix(RVector values, int[] dimensions, IReadOnlyList<string?>?[]? labels, IReadOnlyList<string?>? axes)
    {
        Values = values;
        RowCount = dimensions[0];
        ColumnCount = dimensions[1];
        DimensionNames = labels is null ? null : new OwnedList<IReadOnlyList<string?>?>(labels);
        AxisNames = axes;
    }
    /// <summary>Gets the first dimension.</summary>
    public int RowCount { get; }
    /// <summary>Gets the second dimension.</summary>
    public int ColumnCount { get; }
    /// <summary>Gets the column-major element vector.</summary>
    public RVector Values { get; }
    /// <summary>Gets the optional labels for each dimension.</summary>
    public IReadOnlyList<IReadOnlyList<string?>?>? DimensionNames { get; }
    /// <summary>Gets the optional axis names from the dimnames list. The dim vector can have its own element names.</summary>
    public IReadOnlyList<string?>? AxisNames { get; }
}
