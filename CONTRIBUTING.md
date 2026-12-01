# Contributing

Use synthetic or redistributable examples when reporting a format discrepancy. Include the R producer version, serialization version, compression, .NET runtime, expected R value and observed result. Follow the private reporting instructions for security issues. [Security policy](SECURITY.md)

Set `KEELMATRIX_NO_TELEMETRY=1` before building or testing. Install the SDK in `global.json` and .NET 10 and 11 runtimes. Use a targeted `dotnet test --filter` while editing. Run `pwsh ./build/Validate.ps1` from the repository root before submitting a change. This tests the library, builds both archives and runs the README example in isolated package consumers. R 4.6.2 is needed only to regenerate the corpus.

For format changes, include a fixture with producer provenance or a focused wire-level test, document the supported shape and update API baselines and changelog where applicable. Pull requests should explain the change and give the verification commands.
