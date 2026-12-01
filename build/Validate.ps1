[CmdletBinding()]
param([string]$ReleaseTag, [string]$PreTag, [string]$InspectPackages)
$ErrorActionPreference = 'Stop'
$env:KEELMATRIX_NO_TELEMETRY = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$arguments = @((Join-Path $PSScriptRoot 'validate.py'))
if ($PSBoundParameters.ContainsKey('ReleaseTag')) { $arguments += @('--release-tag', $ReleaseTag) }
if ($PSBoundParameters.ContainsKey('PreTag')) { $arguments += @('--pre-tag', $PreTag) }
if ($PSBoundParameters.ContainsKey('InspectPackages')) { $arguments += @('--inspect-packages', $InspectPackages) }
& python @arguments
exit $LASTEXITCODE
