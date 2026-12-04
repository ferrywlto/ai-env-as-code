[CmdletBinding()]
param([string]$InstallDir)

$ErrorActionPreference = 'Stop'

& (Join-Path $PSScriptRoot 'build-win-x64.ps1')
& (Join-Path $PSScriptRoot 'install-win-x64.ps1') @PSBoundParameters
