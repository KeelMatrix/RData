# KeelMatrix.RData

![Status: Unreleased](https://img.shields.io/badge/Status-Unreleased-yellow)

Read supported RDS and RData datasets into typed .NET values without installing R. The reader preserves R missingness, factor codes, temporal storage and matrix layout for applications that receive existing R files.

> [!IMPORTANT]
> This project is currently under active development and has not yet
> been released. The NuGet package is not available at this time.
> Installation instructions are provided in anticipation of the first
> public release.

## Installation (Coming Soon)

```sh
dotnet add package KeelMatrix.RData --version 0.1.0
```

## Quick start

Create a two-row frame in R with `saveRDS(data.frame(count=c(4L, NA_integer_)), "measurements.rds")`. Run the following program from the directory containing the file. It prints `4`.

```csharp
using KeelMatrix.RData;

using var stream = File.OpenRead("measurements.rds");
var frame = (RDataFrame)RDataReader.ReadRds(stream);
var counts = (RIntegerVector)frame.GetColumn("count").Value;
Console.WriteLine(counts[0]);
```

For a reproducible example, the package guide includes an R expression that creates a three-row fixture, a complete C# consumer and its expected output. [Package guide](src/KeelMatrix.RData/README.md)

## File compatibility

Use `ReadRds` for one value or `ReadRData` for ordered workspace bindings. The reader accepts plain and gzip XDR versions 2 and 3 and the documented base vector, matrix, factor, temporal and frame profiles. Results expose owned, read-only values. Matrices can carry names on their dimension sizes and labels. Frames with zero columns retain their row labels whether R writes an empty names vector or omits it. Supported base R wrappers preserve the effective names of their vectors. Unsupported members fail the operation. Both synchronous APIs start at the current stream position and leave the stream open. A limit error names the option that stopped the read. Compare that ceiling with the expected input size or export a smaller dataset. The package guide defines the 0.1.0 profile, encoding rules, cancellation behavior, errors and configurable limits. [Supported data and limits](src/KeelMatrix.RData/README.md#supported-files-and-values)

## Privacy and security

The parser works locally. Shared activation and heartbeat measurement can use local storage and the network after an eligible read. Set `KEELMATRIX_NO_TELEMETRY=1` to opt out. [Privacy](PRIVACY.md) · [Security policy](SECURITY.md)

For build commands, fixture provenance and verification, see the [contribution guide](CONTRIBUTING.md).
