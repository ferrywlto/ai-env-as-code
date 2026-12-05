# Build the Windows x64 Native AOT executable from this source checkout.
# Run in x64 PowerShell 7 with the .NET 10 SDK and standalone Visual Studio
# Build Tools with the Desktop development with C++ workload. AEC launches
# Git as a subprocess. Install Git for Windows and make git.exe available on
# PATH. GitHub Desktop is optional.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

if ($args.Count -ne 0) {
    throw 'Usage: ./scripts/build-win-x64.ps1'
}

if ($PSVersionTable.PSVersion.Major -lt 7) {
    throw 'PowerShell 7 is required. Open x64 PowerShell 7 (pwsh) and rerun this script.'
}

# Check the OS and the shell separately before invoking the native toolchain.
if (-not $IsWindows -or [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'This build script supports only Windows on x64.'
}
if ([System.Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne 'X64') {
    throw 'This build script requires x64 PowerShell 7. Open the x64 edition of pwsh and rerun it.'
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'The .NET 10 SDK is required to build aec.'
}

# Handle native exit codes explicitly even if the caller opts into native errors.
$PSNativeCommandUseErrorActionPreference = $false
$installedSdks = & dotnet --list-sdks
if ($LASTEXITCODE -ne 0 -or -not ($installedSdks -match '^10\.')) {
    throw 'The .NET 10 SDK is required to build aec.'
}

# $PSScriptRoot is the absolute directory containing this script, regardless
# of the caller's current directory. Keep generated output in the ignored
# artifacts folder rather than alongside source files.
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $repoRoot 'src/Aec/Aec.csproj'
$output = Join-Path $repoRoot 'artifacts/aec-win-x64'

& dotnet publish $project `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    '-p:AssemblyName=aec' `
    '-p:PublishAot=true' `
    --output $output

if ($LASTEXITCODE -ne 0) {
    throw "Native AOT publish failed with exit code $LASTEXITCODE. If the output says 'Platform linker not found', install standalone Visual Studio Build Tools with the Desktop development with C++ workload, MSVC x64/x86 tools, and a Windows SDK."
}

$artifact = Join-Path $output 'aec.exe'
if (-not (Test-Path -LiteralPath $artifact -PathType Leaf)) {
    throw "Native AOT build did not produce an executable at $artifact."
}

Write-Output "Built $artifact"
