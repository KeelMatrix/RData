# Changelog

User-visible changes to KeelMatrix.RData are recorded here.

## [Unreleased]

## [0.1.0] - 2026-12-13

### Added

- Reads plain or gzip-compressed [RDS and RData files](src/KeelMatrix.RData/README.md#supported-files-and-values) (XDR versions 2 and 3) in .NET without an R runtime.
- Returns typed vectors, column-major matrices and base data frames while preserving workspace order, names and row labels.
- Distinguishes R `NA` from ordinary `NaN` and retains factor codes, levels and ordering.
- Preserves the original numeric values of `Date` and `POSIXct` vectors and any `POSIXct` time zone.
- Supports cancellation and [per-read limits](src/KeelMatrix.RData/README.md#stream-behavior-and-limits) while leaving the caller’s stream open.
- Reports malformed data, unsupported objects and exceeded limits through `RDataException` without returning partial results.
