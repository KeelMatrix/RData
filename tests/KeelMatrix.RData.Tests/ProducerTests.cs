using Xunit;

namespace KeelMatrix.RData.Tests;

public class ProducerTests
{
    internal static string Fixture(string name) => Path.Combine(Environment.GetEnvironmentVariable("RDATA_FIXTURE_DIR") ?? Path.Combine(AppContext.BaseDirectory, "Fixtures"), name);

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void MetadataCarrierNamesPreserveTheProjectedValues(int version)
    {
        using var workspace = File.OpenRead(Fixture($"carriers-v{version}.rda"));
        var doc = RDataReader.ReadRData(workspace);
        using var rds = File.OpenRead(Fixture($"matrix_named-v{version}.rds"));
        Matrix(RDataReader.ReadRds(rds));
        foreach (var form in new[] { "plain", "named" })
        {
            RValue Get(string key) => doc.GetObject(key + "_" + form).Value;
            Matrix(Get("matrix"));
            var extent = Assert.IsType<RMatrix>(Get("extent"));
            Assert.Null(extent.AxisNames);
            Assert.Null(extent.DimensionNames);
            Assert.Equal((1, 2), (extent.RowCount, extent.ColumnCount));
            var text = Assert.IsType<RStringVector>(extent.Values);
            Assert.Equal(("one", "two"), (text[0], text[1]));
            var flags = Assert.IsType<RLogicalVector>(Assert.IsType<RMatrix>(Get("logical")).Values);
            Assert.Equal((false, true), (flags[0], flags[1]));
            var empty = Assert.IsType<RMatrix>(Get("empty_grid"));
            Assert.Equal((0, 3, 0), (empty.RowCount, empty.ColumnCount, empty.Values.Length));
            var vector = Assert.IsType<RIntegerVector>(Get("vector"));
            Assert.Equal(new[] { "left", "right" }, vector.Names);
            var factor = Assert.IsType<RFactorVector>(Get("factor"));
            Assert.True(factor.IsOrdered);
            Assert.Equal(new[] { "A", "B" }, factor.Levels);
            Assert.Equal((2, 1), (factor[0], factor[1]));
            var date = Assert.IsType<RTemporalVector>(Get("date"));
            Assert.Equal(new[] { "Date" }, date.Classes);
            Assert.Equal(4, Assert.IsType<RIntegerVector>(date.Storage)[0]);
            var instant = Assert.IsType<RTemporalVector>(Get("instant"));
            Assert.Equal(new[] { "POSIXct", "POSIXt" }, instant.Classes);
            Assert.Equal(new[] { "UTC" }, instant.TimeZone);
            Assert.Equal(0.5, Assert.IsType<RDoubleVector>(instant.Storage)[0]);
            var stringRows = Assert.IsType<RDataFrame>(Get("rows_string"));
            Assert.Equal("v", Assert.Single(stringRows.Columns).Name);
            Assert.Equal(new[] { "A", "B" }, Assert.IsType<RStringRowNames>(stringRows.RowNames).Labels);
            var intRows = Assert.IsType<RDataFrame>(Get("rows_integer"));
            Assert.Equal(new[] { 9, 11 }, Assert.IsType<RIntegerRowNames>(intRows.RowNames).Labels);
        }

        static void Matrix(RValue value)
        {
            var m = Assert.IsType<RMatrix>(value);
            Assert.Equal((1, 2), (m.RowCount, m.ColumnCount));
            Assert.Equal(new[] { "rows", "cols" }, m.AxisNames);
            Assert.Equal(new[] { "r" }, m.DimensionNames![0]);
            Assert.Equal(new[] { "x", "y" }, m.DimensionNames[1]);
            var data = Assert.IsType<RDoubleVector>(m.Values);
            Assert.Equal((12d, 15d), (data[0], data[1]));
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void ZeroColumnFramesPreserveEveryRowNameForm(int version)
    {
        using var workspace = File.OpenRead(Fixture($"carriers-v{version}.rda"));
        var doc = RDataReader.ReadRData(workspace);
        using var rds = File.OpenRead(Fixture($"strings_absent-v{version}.rds"));
        var single = Assert.IsType<RDataFrame>(RDataReader.ReadRds(rds));
        Assert.Empty(single.Columns);
        Assert.Equal(new[] { "A", "B" }, Assert.IsType<RStringRowNames>(single.RowNames).Labels);
        foreach (var form in new[] { "absent", "empty" })
        {
            RRowNames Rows(string key, int count)
            {
                var frame = Assert.IsType<RDataFrame>(doc.GetObject(key + "_" + form).Value);
                Assert.Empty(frame.Columns);
                Assert.Equal(count, frame.RowCount);
                return frame.RowNames;
            }
            Assert.Empty(Assert.IsType<RIntegerRowNames>(Rows("zero_int", 0)).Labels);
            Assert.Empty(Assert.IsType<RStringRowNames>(Rows("zero_str", 0)).Labels);
            Assert.Equal(new[] { "A", "B" }, Assert.IsType<RStringRowNames>(Rows("strings", 2)).Labels);
            Assert.Equal(new[] { 9, 11 }, Assert.IsType<RIntegerRowNames>(Rows("ints", 2)).Labels);
            Assert.True(Assert.IsType<RCompactRowNames>(Rows("automatic", 2)).IsAutomatic);
            Assert.False(Assert.IsType<RCompactRowNames>(Rows("explicit", 2)).IsAutomatic);
        }
    }

    [Theory]
    [InlineData("integer")]
    [InlineData("double")]
    [InlineData("logical")]
    [InlineData("character")]
    public void ReadsEffectiveRVectorAttributes(string type)
    {
        foreach (var form in new[] { "plain", "wrapped", "renamed", "unnamed" })
        {
            using var stream = File.OpenRead(Fixture($"{type}.{form}.rds"));
            var v = Assert.IsAssignableFrom<RVector>(RDataReader.ReadRds(stream));
            Assert.Equal(2, v.Length);
            if (form == "unnamed") Assert.Null(v.Names);
            else Assert.Equal(form == "renamed" ? new[] { "b", "c" } : new[] { "a", "b" }, v.Names);
            switch (type)
            {
                case "integer": var i = Assert.IsType<RIntegerVector>(v); Assert.Equal((2, 4), (i[0], i[1])); break;
                case "double": var d = Assert.IsType<RDoubleVector>(v); Assert.Equal((2.5, 4.5), (d[0], d[1])); break;
                case "logical": var l = Assert.IsType<RLogicalVector>(v); Assert.Equal((false, true), (l[0], l[1])); break;
                case "character": var s = Assert.IsType<RStringVector>(v); Assert.Equal(("a", "b"), (s[0], s[1])); break;
            }
        }
    }

    [Fact]
    public void ReadsSortedFrameAndWorkspace()
    {
        using var frame = File.OpenRead(Fixture("sorted-frame.rds"));
        using var workspace = File.OpenRead(Fixture("sorted.rda"));
        foreach (var v in new RValue[] { Assert.IsType<RDataFrame>(RDataReader.ReadRds(frame)).GetColumn("score").Value,
            RDataReader.ReadRData(workspace).GetObject("score").Value })
        {
            var d = Assert.IsType<RDoubleVector>(v);
            Assert.Equal((2.5, 4.5), (d[0], d[1]));
            Assert.Equal(new[] { "a", "b" }, d.Names);
        }
    }

    [Theory]
    [InlineData("v2-plain")]
    [InlineData("v3-plain")]
    [InlineData("v2-gzip")]
    [InlineData("v3-gzip")]
    public void ReadsRProducedCorpus(string format)
    {
        using var rds = File.OpenRead(Fixture($"observations-{format}.rds"));
        var frame = Assert.IsType<RDataFrame>(RDataReader.ReadRds(rds));
        Assert.Equal(3, frame.RowCount);
        Assert.Equal(new[] { "x", "g" }, frame.Columns.Select(c => c.Name));
        var numbers = Assert.IsType<RDoubleVector>(frame.GetColumn("x").Value);
        Assert.Equal(0x7ff00000000007a2UL, numbers.GetRawBits(1));
        Assert.True(numbers.IsMissing(1));
        Assert.Equal(0x7ff8000000000000UL, numbers.GetRawBits(2));
        Assert.False(numbers.IsMissing(2));
        Assert.True(Assert.IsType<RCompactRowNames>(frame.RowNames).IsAutomatic);
        using var rda = File.OpenRead(Fixture($"workspace-{format}.rda"));
        var doc = RDataReader.ReadRData(rda);
        var oracle = File.ReadAllLines(Fixture("expected.txt"));
        Assert.Equal(oracle[1].Substring(8).Split('|'), doc.Objects.Select(o => o.Name));
        Assert.IsType<RDataFrame>(doc.GetObject("observations").Value);
        var grid = Assert.IsType<RMatrix>(doc.GetObject("grid").Value);
        Assert.Equal((2, 3), (grid.RowCount, grid.ColumnCount));
        Assert.Equal(new[] { "rows", "cols" }, grid.AxisNames);
        Assert.Equal(new[] { "u", "v", "w" }, grid.DimensionNames![1]);
        var data = Assert.IsType<RIntegerVector>(grid.Values);
        Assert.Equal(new int?[] { 1, null, -2, 4, 5, 6 }, Enumerable.Range(0, 6).Select(i => data[i]));
        var logical = Assert.IsType<RLogicalVector>(doc.GetObject("flags").Value);
        Assert.Equal(new string?[] { "dup", "dup", "" }, logical.Names);
        Assert.Equal(new bool?[] { true, false, null }, Enumerable.Range(0, 3).Select(i => logical[i]));
        var labels = Assert.IsType<RStringVector>(doc.GetObject("labels").Value);
        Assert.Equal(new string?[] { "", null, "雪", "é" }, Enumerable.Range(0, 4).Select(i => labels[i]));
        var factor = Assert.IsType<RFactorVector>(doc.GetObject("categories").Value);
        Assert.True(factor.IsOrdered);
        Assert.Equal(new string?[] { "b", "c", null }, factor.Levels);
        Assert.Equal(3, factor[0]);
        Assert.Null(factor[1]);
        var date = Assert.IsType<RTemporalVector>(doc.GetObject("calendar").Value);
        Assert.Equal(new[] { "Date" }, date.Classes);
        Assert.IsType<RIntegerVector>(date.Storage);
        var time = Assert.IsType<RTemporalVector>(doc.GetObject("instants").Value);
        Assert.Equal(new[] { "UTC" }, time.TimeZone);
        Assert.Equal(-0.5, Assert.IsType<RDoubleVector>(time.Storage)[0]);
        Assert.Equal(0, Assert.IsType<RMatrix>(doc.GetObject("empty_grid").Value).Values.Length);
        Assert.Equal(0, Assert.IsType<RDataFrame>(doc.GetObject("empty").Value).RowCount);
        var rows = Assert.IsType<RDataFrame>(doc.GetObject("rows").Value);
        Assert.Equal(new[] { "first", "second" }, Assert.IsType<RStringRowNames>(rows.RowNames).Labels);
        var explicitRows = Assert.IsType<RDataFrame>(doc.GetObject("explicit").Value);
        Assert.False(Assert.IsType<RCompactRowNames>(explicitRows.RowNames).IsAutomatic);
        var down = Assert.IsType<RIntegerVector>(doc.GetObject("seq_down").Value);
        Assert.Equal(new int?[] { 5, 4, 3, 2, 1 }, Enumerable.Range(0, down.Length).Select(i => down[i]));
    }
}
