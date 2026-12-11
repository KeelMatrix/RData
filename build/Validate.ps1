<#
.SYNOPSIS
Validates the repository and its NuGet packages. See build/README.md for prerequisites.
.DESCRIPTION
Release checks require document-level headings in the target entry. The first release needs a bullet with visible note text under Added.
Checkboxes count only when the item contains visible note text beyond the marker and any HTML comments.
.PARAMETER PreTag
Verifies the finalized changelog, committed root README, packed README and release package before tagging.
.PARAMETER ReleaseTag
Runs the same release checks and verifies that the tag resolves to the current commit.
#>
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
