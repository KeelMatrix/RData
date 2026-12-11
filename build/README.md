# Repository validation

Use PowerShell, Git, Python 3.10 or later, the .NET SDK specified in `global.json` and .NET 10 and 11 runtimes. From the repository root, install the build-only Markdown parser in your active Python environment and run validation.

```sh
python -m pip install --require-hashes --only-binary=:all: -r build/requirements.txt
pwsh ./build/Validate.ps1
```

The script sets the telemetry opt-out, checks repository metadata, restores locked dependencies, verifies formatting, builds, tests, audits dependencies and inspects the two archives in `artifacts/packages/`. Clean temporary package consumers run the packaged README example on both hosts and verify which library asset was loaded. Temporary consumer directories are removed at the end.

To check existing archives against the current checkout, run `pwsh ./build/Validate.ps1 -InspectPackages artifacts/packages`. The inspector checks every archive entry, direct dependency and framework-specific DLL/symbol pair. The full validator also runs controlled archive regressions and compiles nullable metadata access in clean consumers.

Keep the status badge, development notice and `Installation (Coming Soon)` heading in the root README throughout first-release review. Ordinary builds and packs can run with those markers. The package embeds `src/KeelMatrix.RData/README.md`.

After first-release review accepts the candidate, remove the badge and notice, restore `## Install` and check the installation command and affected links. Commit and push the README and dated changelog together. Independently verify the resulting commit and package, obtain green CI and obtain release authorization for that exact commit before tagging. If the first release is suspended or fails, check NuGet.org availability and restore the markers on `main` while the package is still unpublished.

Before creating a release tag, run `pwsh ./build/Validate.ps1 -PreTag v0.1.0` with the intended tag. The first release requires a dated heading of the form `## [0.1.0] - YYYY-MM-DD`. Its only category is `### Added`, with at least one bullet containing visible note text for that release. Put headings at document level. A heading inside a list item or a block quote in the target entry fails validation. Bullets may contain nested details. To show a heading as an example, put it in a fenced code block alongside a real note.

Checked and unchecked items both qualify when they describe a change. For example, `- [x] Reads RDS vectors.` supplies a note. A checkbox with only an HTML comment leaves the label empty.

Use Markdown for release entries. HTML comments and fenced examples can remain in the file. The check ignores their contents and rejects other raw HTML. Inline formatting and links preserve visible version labels. The target must appear only once across release headings, including subheadings under Unreleased or another version. Unreleased may hold unrelated future work. Both the pre-tag command and the tag workflow require the package icon. The workflow also verifies that the tag points to the checkout.

Pushes to `main`, pull requests targeting `main` and manual runs start CI on Windows x64, Linux x64 and macOS arm64. Each runner validates the package and clean consumers, then generates fresh fixtures with R 4.6.2 and runs the full test project against them on .NET 10 and 11. See the [R fixture generator](../tests/KeelMatrix.RData.Tests/generate.R).

Both release modes reject each unreleased marker in the committed root README and in the README inside the binary package. The tag workflow uploads the verified archives only after these checks pass. The publishing job uses those archives.
