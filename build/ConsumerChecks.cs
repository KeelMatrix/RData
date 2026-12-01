using System.Collections;
using KeelMatrix.RData;

internal static class ConsumerChecks
{
    internal static void Run(string fixtures)
    {
        using var workspace = File.OpenRead("workspace.rda");
        var doc = RDataReader.ReadRData(workspace);
        View(doc.Objects);
        var frame = (RDataFrame)doc.GetObject("observations").Value;
        View(frame.Columns);
        var factor = (RFactorVector)doc.GetObject("categories").Value;
        View(factor.Levels);
        string? missingLevel = factor.Levels[2];
        var matrix = (RMatrix)doc.GetObject("grid").Value;
        View(matrix.AxisNames!);
        View(matrix.DimensionNames!);
        foreach (var axis in matrix.DimensionNames!) View(axis!);
        var temporal = (RTemporalVector)doc.GetObject("instants").Value;
        View(temporal.Classes);
        View(temporal.TimeZone!);
        string kind = temporal.Classes[0];
        string zone = temporal.TimeZone![0];
        var date = (RTemporalVector)doc.GetObject("calendar").Value;
        View(date.Classes);
        var rows = (RStringRowNames)((RDataFrame)doc.GetObject("rows").Value).RowNames;
        View(rows.Labels);
        string first = rows.Labels[0];

        using var metadata = File.OpenRead("metadata.rda");
        var other = RDataReader.ReadRData(metadata);
        var names = ((RVector)other.GetObject("named").Value).Names!;
        View(names);
        string? missingName = names[1];
        var single = (RMatrix)other.GetObject("single_axis").Value;
        View(single.DimensionNames!);
        View(single.DimensionNames![1]!);
        var ints = (RIntegerRowNames)((RDataFrame)other.GetObject("rows_int").Value).RowNames;
        View(ints.Labels);
        if (missingLevel != null || missingName != null || single.DimensionNames[0] != null ||
            single.DimensionNames[1]![0] != null || single.AxisNames != null || date.TimeZone != null ||
            kind != "POSIXct" || zone != "UTC" || first != "first" || ints.Labels[1] != 11 ||
            !ReferenceEquals(doc.Objects[0].Value, frame) || !ReferenceEquals(frame.Columns[0], frame.GetColumn("x")))
            throw new InvalidDataException("Unexpected public metadata, order or name lookup.");

        foreach (int version in new[] { 2, 3 })
        {
            using var rds = File.OpenRead(Path.Combine(fixtures, $"matrix_named-v{version}.rds"));
            var grid = (RMatrix)RDataReader.ReadRds(rds);
            using var rda = File.OpenRead(Path.Combine(fixtures, $"carriers-v{version}.rda"));
            var cases = RDataReader.ReadRData(rda);
            var empty = (RDataFrame)cases.GetObject("strings_absent").Value;
            if (grid.RowCount != 1 || grid.ColumnCount != 2 || grid.AxisNames![1] != "cols" ||
                grid.DimensionNames![1]![1] != "y" || empty.Columns.Count != 0 || empty.RowCount != 2 ||
                ((RStringRowNames)empty.RowNames).Labels[1] != "B")
                throw new InvalidDataException("Unexpected named matrix or zero-column frame.");
            foreach (var extension in new[] { "rds", "rda" })
            {
                using var input = File.OpenRead(Path.Combine(fixtures, $"null_column-v{version}.{extension}"));
                try
                {
                    if (extension == "rds") RDataReader.ReadRds(input);
                    else RDataReader.ReadRData(input);
                    throw new InvalidDataException("A NULL column was accepted.");
                }
                catch (RDataException ex) when (ex.Error == RDataError.UnsupportedType && ex.DecodedOffset.HasValue)
                {
                    input.Position = ex.DecodedOffset.Value;
                    if (input.ReadByte() != 0 || input.ReadByte() != 0 || input.ReadByte() != 0 ||
                        input.ReadByte() != 254 || ex.TypeIdentifier != 254)
                        throw new InvalidDataException("Reported type differs from the serialized NULL record.", ex);
                }
            }
        }
    }

    private static void View<T>(IReadOnlyList<T> view)
    {
        if (view is IList { IsReadOnly: false } || view is ICollection<T> { IsReadOnly: false } ||
            view is ICollection { SyncRoot: Array })
            throw new InvalidDataException("A result exposes its storage or a mutable collection interface.");
        if (!Enumerable.Range(0, view.Count).Select(i => view[i]).SequenceEqual(view))
            throw new InvalidDataException("Index and enumeration order differ.");
    }
}
