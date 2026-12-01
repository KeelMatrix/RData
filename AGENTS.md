# Working on RData

The library lives in `src/KeelMatrix.RData`. The tests and their R fixture generator live in `tests/KeelMatrix.RData.Tests`. Locate the relevant parser or projection and its tests before editing. Keep unrelated changes out of a patch.

Set `KEELMATRIX_NO_TELEMETRY=1` before development commands. Start with a filtered `dotnet test` for the affected behavior. Run `pwsh ./build/Validate.ps1` for changes to the public API, serialization profile or package. Document the commands and results in the pull request.
