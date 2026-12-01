# Repository validation

From the repository root, run `pwsh ./build/Validate.ps1` with Python 3.10 or later, Git, the .NET SDK specified in `global.json` and .NET 10 and 11 runtimes. The script sets the telemetry opt-out, checks repository metadata, restores locked dependencies, verifies formatting, builds, tests, audits dependencies and inspects the two archives in `artifacts/packages/`. Clean temporary package consumers run the packaged README example on both hosts and verify which library asset was loaded. Temporary consumer directories are removed at the end.

The CI workflow supports a manual run on a selected revision. Release tags run the same checks with additional tag, changelog and icon validation before the publishing job. To regenerate the original fixtures, see the [R fixture generator](../tests/KeelMatrix.RData.Tests/generate.R).
