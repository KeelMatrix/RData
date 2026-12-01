# KeelMatrix.RData

Read supported RDS and RData datasets into typed .NET values without installing R.

## Install

```sh
dotnet add package KeelMatrix.RData --version 0.1.0
```

## Read a data frame

For this example, create `observations.rds` in R. Run the C# program from the directory containing the file.

```r
saveRDS(data.frame(x=c(1, NA_real_, NaN), g=factor(c("a", "b", "a"))), "observations.rds", version=3)
```

```csharp
using KeelMatrix.RData;

using var input = File.OpenRead("observations.rds");
var frame = (RDataFrame)RDataReader.ReadRds(input);
var x = (RDoubleVector)frame.GetColumn("x").Value;
Console.WriteLine(frame.RowCount);  // 3
Console.WriteLine(x.IsMissing(1));  // True
Console.WriteLine(x.IsMissing(2));  // False: ordinary NaN
```

## Supported files and values

Use `ReadRds` for one value and `ReadRData` for a named workspace (`.RData` or `.rda`). Both accept XDR version 2 or 3, plain or gzip. Workspace headers accept LF or CRLF. A workspace contains ordered `Objects`. Index access preserves duplicate and empty names. `GetObject` and `GetColumn` compare names ordinally and throw `InvalidOperationException` for an ambiguous match or `KeyNotFoundException` for an absent name.

| R data | .NET representation |
|---|---|
| NULL | `RNull` |
| Integer, logical, character | Nullable indexers on `RIntegerVector`, `RLogicalVector`, `RStringVector`. R NA differs from zero, false and empty text. |
| Double | `RDoubleVector` retains every binary64 word. `GetRawBits` preserves signed zero, infinity and NaN payloads. `IsMissing` recognizes a NaN whose low 32 bits equal 1954, including signed and quieted NA. |
| Dense two-dimensional atomic matrix | `RMatrix.Values` uses column-major order. Its zero-based index is `row + column * RowCount`. Dimension labels come from the two entries of `dimnames`. `AxisNames` comes from names on that list. R may also name the two sizes in `dim`. |
| Base data.frame | `RDataFrame.Columns` preserves order and duplicate names. Columns are equal-length vectors. `RowNames` exposes compact (count and automatic status), explicit integer, or nonmissing explicit string labels. A zero-column frame accepts absent or empty column names and retains its row count and row labels. |
| factor, ordered + factor | `RFactorVector` preserves ordered levels and nullable one-based codes. A valid code can select an NA level. |
| Date, POSIXct + POSIXt | `RTemporalVector` preserves numeric storage, nonmissing classes and optional POSIXct time zone. A present time zone contains a nonmissing string. Date accepts integer or double storage. POSIXct uses doubles. |

The semantic attributes are `names`, `dim`, `dimnames`, `class`, `row.names`, `levels` and `tzone` on their respective shapes. A vector holding metadata can itself have a character `names` attribute of matching length. The reader validates these inner names and exposes the metadata values in order. Symbols may refer to earlier symbols. The admitted base ALTREP constructors are `compact_intseq`, `compact_realseq`, `wrap_integer`, `wrap_real`, `wrap_logical` and `wrap_string`. Compact sequences expand by count with step +1 or −1. A wrapped vector preserves the wrapper’s effective attributes, including renamed or removed element names.

Explicit ASCII, UTF-8 and Latin-1 text is decoded strictly. Version 3 unmarked strings use the declared native encoding from this set, including case-insensitive registered aliases such as ISO646-US, CP819 and ISO_8859-1:1987. An embedded NUL is invalid in both values and metadata. Version 2 unmarked strings must be ASCII. Bytes-encoded strings, other encodings, ASCII serialization, native-endian serialization and compression wrappers other than gzip are unsupported.

Custom classes (including tibble, haven and AsIs), unknown or duplicate attributes, lists as values or columns, complex/raw vectors, sparse or higher-dimensional arrays, arbitrary ALTREP, environments, functions, promises, external pointers and S4 objects fail the whole read. For a custom data-frame class, export a supported base data frame at the producer.

## Stream behavior and limits

Reads start at the stream's current position and can buffer ahead. A finite, readable stream can be nonseekable. The caller owns the stream after success, failure or cancellation. Use separate streams for concurrent operations. The result owns its data and exposes read-only collections. Reading materializes the entire admitted value.

An optional `CancellationToken` is checked before the first read and during decoding and vector processing. A blocking synchronous `Stream.Read` must return before cancellation can take effect. One root can span gzip members. Successful reads consume through the decoded end and validate each parsed member's optional header checksum, data CRC and size. Extra decoded bytes fail. The reader can ignore non-member bytes after a complete member, including some incomplete headers. Other truncated headers can raise `InvalidFormat`.

|`RDataReadOptions` ceiling|Default maximum|
|---|---:|
|Input bytes read|256 MiB|
|Decoded bytes|512 MiB|
|Aggregate vector elements, including metadata and expanded sequences|16,777,216|
|Serialized nodes, including symbols, references and attribute cells|1,000,000|
|Nested depth (root = 1)|64|
|Encoded bytes per string|1 MiB|
|Aggregate encoded string bytes, including the native encoding name|64 MiB|
|Attributes per object|32|

Pass lower ceilings for smaller jobs, for example `new RDataReadOptions(maxInputBytes: 1048576)`. A zero ceiling allows zero units. These budgets measure file structures. Actual process memory also depends on objects, strings and runtime overhead.

`RDataException.Error` distinguishes `InvalidFormat`, `UnsupportedFormat`, `UnsupportedType`, `UnsupportedClass`, `UnsupportedEncoding`, `InvalidReference`, `LimitExceeded` and `TrailingDecodedData`. `DecodedOffset` and `TypeIdentifier` supply the decoded byte location and serialized type when known. For example, a NULL column is rejected with serialized type 254. For `LimitExceeded`, the message names the `RDataReadOptions` property. Compare that ceiling with the expected data, including metadata. Increase a deliberately lowered limit within the documented default if appropriate, or export a smaller dataset. Caller I/O errors, invalid arguments and cancellation use standard .NET exceptions.

## Compatibility and privacy

NuGet includes `net8.0` and `netstandard2.0` assets. The validation suite targets .NET 10 and 11 on Windows x64, Linux x64 and macOS arm64. The parser runs locally. It executes no R code and performs no external resource lookup.

A completed non-NULL RDS value or nonempty workspace is eligible for shared activation and heartbeat measurement. This includes a zero-row frame. The shared client can persist local queue/identity data and send best-effort signals. Set `KEELMATRIX_NO_TELEMETRY=1` to opt out. Input values, names, dimensions, paths and errors are excluded. [Privacy details](https://github.com/KeelMatrix/RData/blob/main/PRIVACY.md)
