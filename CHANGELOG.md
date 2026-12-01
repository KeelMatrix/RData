# Changelog

User-visible changes to KeelMatrix.RData are recorded here.

## [Unreleased]

### Added

- Initial 0.1.0 reader for data-only XDR v2/v3 RDS and RData streams, including gzip input.
- Typed vectors, matrices, frames, factors and temporal storage with R missing-value and name fidelity.
- Per-read resource ceilings, typed format errors with record context and named limit diagnostics, and cancellation on synchronous streams.
