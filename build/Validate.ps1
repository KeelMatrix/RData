[CmdletBinding()]
param([string]$ReleaseTag)
$ErrorActionPreference = 'Stop'
$env:KEELMATRIX_NO_TELEMETRY = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$arguments = @((Join-Path $PSScriptRoot 'validate.py'))
if ($PSBoundParameters.ContainsKey('ReleaseTag')) { $arguments += @('--release-tag', $ReleaseTag) }
& python @arguments
exit $LASTEXITCODE
