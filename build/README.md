# Repository validation

From the repository root, run `pwsh ./build/Validate.ps1` with Python 3.10 or later, Git, the .NET SDK specified in `global.json` and .NET 10 and 11 runtimes. The script sets the telemetry opt-out, checks repository metadata, restores locked dependencies, verifies formatting, builds, tests, audits dependencies and inspects the two archives in `artifacts/packages/`. Clean temporary package consumers run the packaged README example on both hosts and verify which library asset was loaded. Temporary consumer directories are removed at the end.

To check existing archives against the current checkout, run `pwsh ./build/Validate.ps1 -InspectPackages artifacts/packages`. The inspector checks every archive entry, direct dependency and framework-specific DLL/symbol pair. The full validator also runs controlled archive regressions and compiles nullable metadata access in clean consumers.

Before creating a release tag, run `pwsh ./build/Validate.ps1 -PreTag v0.1.0` with the intended tag. The first release requires one dated level-two heading for the target version, an Added section beneath it and the package icon. The target must appear only once across release headings, including subheadings under Unreleased or another version. Unreleased may hold unrelated future work. The tag workflow uses the same validation and checks that the tag points to the checkout.

The CI workflow supports a manual run on a selected revision. Release tags run the same checks with additional tag, changelog and icon validation before the publishing job. To regenerate the original fixtures, see the [R fixture generator](../tests/KeelMatrix.RData.Tests/generate.R).
