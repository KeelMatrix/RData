# Changelog

User-visible changes to KeelMatrix.RData are recorded here.

## [Unreleased]

### Added

- Initial 0.1.0 reader for data-only XDR v2/v3 RDS and RData streams, including gzip input.
- Typed vectors, matrices, factors and temporal storage with R missing values and named metadata vectors. Data frames preserve row labels even with zero columns.
- Per-read resource ceilings, typed format errors with record context and named limit diagnostics, and cancellation on synchronous streams.
- The .NET Standard 2.0 package asset requires System.Text.Json 10.0.16 or later for telemetry.
