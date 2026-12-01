namespace KeelMatrix.RData;

internal sealed partial class Parser
{
    private static Node? Attribute(Node node, string name) =>
        node.Attributes != null && node.Attributes.TryGetValue(name, out var value) ? value : null;

    private static T[]? AttributeVector<T>(Node node, string name, Sexp type) =>
        Attribute(node, name) is Node value ? MetadataVector<T>(value, type) : null;

    private static T[] MetadataVector<T>(Node node, Sexp type)
    {
        if (node.Type != type || node.Data is not T[] values) throw node.Error();
        // Names on a metadata vector label its entries; only the entries feed the public field.
        while (node.Attributes != null)
        {
            Allow(node, "names");
            node = node.Attributes["names"];
            if (node.Type != Sexp.String || node.Data is not string?[] names || names.Length != values.Length)
                throw node.Error();
        }
        return values;
    }

    private static void Allow(Node node, params string[] names)
    {
        if (node.Attributes is null) return;
        foreach (string key in node.Attributes.Keys)
            if (Array.IndexOf(names, key) < 0) throw node.Error(RDataError.UnsupportedClass);
    }

    private static IReadOnlyList<string?>? Names(Node node, int length)
    {
        string?[]? names = AttributeVector<string?>(node, "names", Sexp.String);
        if (names == null) return null;
        if (names.Length != length) throw node.Error();
        return new OwnedList<string?>(names);
    }

    private static RVector Atomic(Node node)
    {
        if (node.Data is not Array data) throw node.Error(RDataError.UnsupportedType);
        var names = Names(node, data.Length);
        return node.Type switch
        {
            Sexp.Integer => new RIntegerVector((int[])data, names),
            Sexp.Real => new RDoubleVector((ulong[])data, names),
            Sexp.String => new RStringVector((string?[])data, names),
            Sexp.Logical => new RLogicalVector((int[])data, names),
            _ => throw node.Error(RDataError.UnsupportedType)
        };
    }

    private static bool ClassIs(string?[]? classes, string first, string? second = null) =>
        classes != null && classes.Length == (second == null ? 1 : 2) && classes[0] == first && (second == null || classes[1] == second);

    private RValue Project(Node node)
    {
        token.ThrowIfCancellationRequested();
        if (node.Type == Sexp.Nil) return RNull.Instance;
        string?[]? classes = AttributeVector<string?>(node, "class", Sexp.String);
        if (ClassIs(classes, "data.frame")) return Frame(node);
        if (ClassIs(classes, "factor") || ClassIs(classes, "ordered", "factor"))
        {
            Allow(node, "names", "class", "levels");
            if (Atomic(node) is not RIntegerVector codes) throw node.Error();
            string?[] levels = AttributeVector<string?>(node, "levels", Sexp.String) ?? throw node.Error();
            var seen = new HashSet<string?>(StringComparer.Ordinal);
            for (int i = 0; i < levels.Length; i++)
            {
                CheckInterval(i);
                if (!seen.Add(levels[i])) throw node.Error();
            }
            for (int i = 0; i < codes.Length; i++)
            {
                CheckInterval(i);
                if (codes[i] is int code && (code < 1 || code > levels.Length)) throw node.Error();
            }
            return new RFactorVector(codes, levels, classes!.Length == 2);
        }
        if (ClassIs(classes, "Date") || ClassIs(classes, "POSIXct", "POSIXt"))
        {
            bool date = classes!.Length == 1;
            if (date) Allow(node, "names", "class");
            else Allow(node, "names", "class", "tzone");
            if (node.Type != Sexp.Real && !(date && node.Type == Sexp.Integer)) throw node.Error();
            var zone = AttributeVector<string?>(node, "tzone", Sexp.String);
            if (zone != null && (zone.Length != 1 || zone[0] == null)) throw node.Error();
            return new RTemporalVector(Atomic(node), classes!, zone!);
        }
        if (classes != null) throw node.Error(RDataError.UnsupportedClass);
        if (Attribute(node, "dim") != null) return Matrix(node);
        Allow(node, "names");
        return Atomic(node);
    }

    private static RMatrix Matrix(Node node)
    {
        Allow(node, "names", "dim", "dimnames");
        int[] dim = AttributeVector<int>(node, "dim", Sexp.Integer)!;
        if (dim.Length != 2) throw node.Error(RDataError.UnsupportedType);
        RVector vector = Atomic(node);
        if (dim[0] < 0 || dim[1] < 0 || (long)dim[0] * dim[1] != vector.Length) throw node.Error();
        var dimnames = Attribute(node, "dimnames");
        if (dimnames == null) return new RMatrix(vector, dim, null, null);
        if (dimnames.Type != Sexp.List || dimnames.Data is not Node[] { Length: 2 } axes) throw dimnames.Error();
        Allow(dimnames, "names");
        IReadOnlyList<string?>?[] labels = new IReadOnlyList<string?>?[2];
        for (int i = 0; i < 2; i++)
        {
            if (axes[i].Type == Sexp.Nil) continue;
            var strings = MetadataVector<string?>(axes[i], Sexp.String);
            if (strings.Length != dim[i]) throw axes[i].Error();
            labels[i] = new OwnedList<string?>(strings);
        }
        return new RMatrix(vector, dim, labels, Names(dimnames, 2));
    }

    private RDataFrame Frame(Node node)
    {
        Allow(node, "class", "row.names", "names");
        if (node.Type != Sexp.List || node.Data is not Node[] children) throw node.Error();
        var names = Names(node, children.Length) ?? (children.Length == 0 ? Array.Empty<string?>() : throw node.Error());
        var rows = RowNames(Attribute(node, "row.names") ?? throw node.Error());
        var columns = new RColumn[children.Length];
        for (int i = 0; i < children.Length; i++)
        {
            string name = names[i] ?? throw node.Error();
            if (Project(children[i]) is not RVector column) throw children[i].Error(RDataError.UnsupportedType);
            if (column.Length != rows.Count) throw node.Error();
            columns[i] = new RColumn(name, column);
        }
        return new RDataFrame(columns, rows);
    }

    private RRowNames RowNames(Node node)
    {
        if (node.Type == Sexp.String)
        {
            var labels = MetadataVector<string?>(node, Sexp.String);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < labels.Length; i++)
            {
                CheckInterval(i);
                if (labels[i] is not string name || !seen.Add(name)) throw node.Error();
            }
            return new RStringRowNames(labels!);
        }
        var integers = MetadataVector<int>(node, Sexp.Integer);
        if (integers.Length == 2 && integers[0] == int.MinValue)
        {
            int count = integers[1];
            if (count == int.MinValue) throw node.Error();
            return new RCompactRowNames(Math.Abs(count), count < 0);
        }
        var unique = new HashSet<int>();
        for (int i = 0; i < integers.Length; i++)
        {
            CheckInterval(i);
            if (integers[i] == int.MinValue || !unique.Add(integers[i])) throw node.Error();
        }
        return new RIntegerRowNames(integers);
    }
}
