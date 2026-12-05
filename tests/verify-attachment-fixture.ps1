# Attach both providers to a repository initialized by AEC on the other OS.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$AecProject,
    [Parameter(Mandatory)][string]$FixtureBundle,
    [Parameter(Mandatory)][ValidateSet('macos-arm64', 'windows-x64')][string]$SourcePlatform
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$AecProject = (Resolve-Path -LiteralPath $AecProject).Path
$FixtureBundle = (Resolve-Path -LiteralPath $FixtureBundle).Path

function Invoke-FixtureGit([string[]]$Arguments) {
    $lines = @(& git @Arguments)
    if ($LASTEXITCODE -ne 0) {
        throw "git $Arguments failed with exit code $LASTEXITCODE."
    }
    $lines
}

function Invoke-FixtureAec([string[]]$Arguments, [int]$ExpectedExitCode = 0) {
    $lines = @(& dotnet $AecProject @Arguments 2>&1)
    $message = $lines -join "`n"
    if ($LASTEXITCODE -ne $ExpectedExitCode) {
        throw "aec $Arguments returned $LASTEXITCODE, expected ${ExpectedExitCode}. $message"
    }
    $message
}

$platform = if ($IsWindows) { 'windows-x64' } elseif ($IsMacOS) { 'macos-arm64' } else {
    throw 'Use Windows x64 or macOS ARM64 for this fixture.'
}
if ($platform -ceq $SourcePlatform) {
    throw 'Source and destination platforms must differ.'
}

# AEC refuses symlinked ancestors, including macOS's /var and /tmp aliases.
$tempBase = if ($IsMacOS) { '/private/tmp' } else { [IO.Path]::GetTempPath() }
$fixtureRoot = Join-Path $tempBase ('aec-attach-' + [guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($fixtureRoot)
$environmentOverrides = @{
    CODEX_HOME = (Join-Path $fixtureRoot 'codex')
    COPILOT_HOME = (Join-Path $fixtureRoot 'copilot')
    GIT_CONFIG_GLOBAL = (Join-Path $fixtureRoot 'isolated.gitconfig')
    GIT_CONFIG_NOSYSTEM = '1'
}
$originalEnvironment = @{}
foreach ($name in $environmentOverrides.Keys) {
    $originalEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}

try {
    foreach ($name in $environmentOverrides.Keys) {
        [Environment]::SetEnvironmentVariable($name, $environmentOverrides[$name], 'Process')
    }
    $repo = Join-Path $fixtureRoot 'destination data'
    Invoke-FixtureGit @('clone', '--quiet', '--config', 'core.autocrlf=false', $FixtureBundle, $repo)
    $sourceCommit = Invoke-FixtureGit @('-C', $repo, 'rev-parse', 'HEAD')
    $originalFiles = @{}
    foreach ($relativePath in @(Invoke-FixtureGit @('-C', $repo, 'ls-tree', '-r', '--name-only', 'HEAD'))) {
        $originalFiles[$relativePath] = (Get-FileHash -LiteralPath (Join-Path $repo $relativePath)).Hash
    }

    $providers = @(
        @{ Name = 'codex'; Home = $env:CODEX_HOME; File = 'AGENTS.md'; Overlay = 'Codex attachment overlay.' },
        @{ Name = 'copilot'; Home = $env:COPILOT_HOME; File = 'copilot-instructions.md'; Overlay = 'Copilot attachment overlay.' }
    )
    $bindingPattern = 'The AEC data repository selected by `--repo` is `(?<repository>[^`]+)`\.'
    foreach ($provider in $providers) {
        $null = [IO.Directory]::CreateDirectory($provider.Home)
        $name = $provider.Name
        $canonical = Join-Path $repo "environment/providers/$name/$($provider.File)"
        $recorded = [regex]::Match([IO.File]::ReadAllText($canonical), $bindingPattern).Groups['repository'].Value
        if (($SourcePlatform -ceq 'windows-x64' -and $recorded -cnotmatch '^[A-Za-z]:\\') -or
            ($SourcePlatform -ceq 'macos-arm64' -and -not $recorded.StartsWith('/'))) {
            throw "Canonical $name binding does not record the advertised source platform: $recorded"
        }

        $declined = Invoke-FixtureAec @($name, 'init', '--repo', $repo) -ExpectedExitCode 1
        if ($declined -notmatch 'bound to a different data repository' -or
            $declined -notmatch '--force-path-change' -or
            @(Get-ChildItem -LiteralPath $provider.Home -Force).Count -ne 0) {
            throw "$name did not require confirmation before modifying its new home. $declined"
        }

        $attached = Invoke-FixtureAec @($name, 'init', '--repo', $repo, '--force-path-change')
        if ($attached -notmatch '(?m)^initialized\s*$') {
            throw "Unexpected $name attachment result. $attached"
        }
        $runtime = [IO.File]::ReadAllText((Join-Path $provider.Home $provider.File))
        $binding = [regex]::Match($runtime, $bindingPattern).Groups['repository'].Value
        if ($binding -cne $repo) {
            throw "$name runtime recorded '$binding' instead of '$repo'."
        }
        $skill = Join-Path $provider.Home 'skills/aec/SKILL.md'
        if (-not (Test-Path -LiteralPath $skill -PathType Leaf)) {
            throw "$name attachment did not install the bundled AEC skill."
        }
    }

    if ((Invoke-FixtureGit @('-C', $repo, 'rev-parse', 'HEAD')) -cne $sourceCommit -or
        @(Invoke-FixtureGit @('-C', $repo, 'status', '--porcelain')).Count -ne 0) {
        throw 'Provider attachment changed the source commit or checkout.'
    }

    # The initial bundle contains authored policy for both OSes. Enrollment is
    # deliberately executed on the destination to generate its local targets.
    $targetPaths = @()
    $destinationCommit = $sourceCommit
    foreach ($provider in $providers) {
        $name = $provider.Name
        $targetRelative = "environment/targets/$platform/$name/$($provider.File)"
        $enrollment = Invoke-FixtureAec @($name, 'init', '--repo', $repo, '--enroll-shared')
        if ($enrollment.Trim() -cne "enrolled $targetRelative") {
            throw "Unexpected $name enrollment result. $enrollment"
        }
        if ((Invoke-FixtureGit @('-C', $repo, 'rev-parse', 'HEAD')) -cne $destinationCommit) {
            throw "$name target enrollment committed automatically."
        }

        # Enrollment requires a clean checkout before generating the next target.
        Invoke-FixtureGit @('-C', $repo, 'add', '--', $targetRelative)
        Invoke-FixtureGit @('-C', $repo, '-c', 'user.name=AEC Fixture', '-c',
            'user.email=fixture@example.invalid', '-c', 'commit.gpgsign=false', 'commit', '--quiet', '-m',
            "Enroll destination $name target for $platform")
        $targetPaths += $targetRelative
        $destinationCommit = Invoke-FixtureGit @('-C', $repo, 'rev-parse', 'HEAD')
    }
    $changedPaths = @(Invoke-FixtureGit @('-C', $repo, 'diff', '--name-only', $sourceCommit, $destinationCommit))
    if ($changedPaths.Count -ne $targetPaths.Count -or
        @(Compare-Object -ReferenceObject $targetPaths -DifferenceObject $changedPaths -CaseSensitive).Count -ne 0) {
        throw "Destination target commit changed unexpected files: $changedPaths"
    }

    $applied = Invoke-FixtureAec @('apply', '--repo', $repo)
    foreach ($provider in $providers) {
        $name = $provider.Name
        if ($applied -notmatch "(?m)^${name}: applied\s*$") {
            throw "Bulk apply did not apply $name. $applied"
        }
        $status = (Invoke-FixtureAec @($name, 'status', '--repo', $repo)) -split '\r?\n'
        $expectedStatusLines = if ($name -ceq 'codex') { 2 } else { 1 }
        if ($status.Count -ne $expectedStatusLines -or @($status | Where-Object { $_ -notmatch ' in_sync$' }).Count) {
            throw "$name did not report all managed files in sync. $status"
        }
        $runtime = [IO.File]::ReadAllText((Join-Path $provider.Home $provider.File))
        $binding = [regex]::Match($runtime, $bindingPattern).Groups['repository'].Value
        if ($binding -cne $repo -or
            -not $runtime.Contains("Attachment policy for $platform.") -or
            $runtime.Contains("Attachment policy for $SourcePlatform.") -or
            -not $runtime.Contains('Shared attachment instructions.') -or
            -not $runtime.Contains($provider.Overlay)) {
            throw "$name runtime does not contain the local binding and expected destination instruction sections."
        }
    }
    if ([IO.File]::ReadAllText((Join-Path $env:CODEX_HOME 'config.toml')) -notmatch '(?m)^personality = "friendly"\s*$') {
        throw 'Codex runtime did not receive the source managed personality.'
    }

    $skillOutput = 'yes' | & dotnet $AecProject skills apply --repo $repo 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "Personal skill apply failed (exit $LASTEXITCODE): $skillOutput"
    }
    foreach ($provider in $providers) {
        $skill = Join-Path $provider.Home 'skills/attachment-example/SKILL.md'
        if (-not [IO.File]::ReadAllText($skill).Contains("Source personal skill from $SourcePlatform.")) {
            throw "$($provider.Name) did not receive the source personal skill."
        }
    }

    foreach ($relativePath in $originalFiles.Keys) {
        if ((Get-FileHash -LiteralPath (Join-Path $repo $relativePath)).Hash -cne $originalFiles[$relativePath]) {
            throw "Source bytes changed in $relativePath."
        }
    }
    if ((Invoke-FixtureGit @('-C', $repo, 'rev-parse', 'HEAD')) -cne $destinationCommit -or
        @(Invoke-FixtureGit @('-C', $repo, 'status', '--porcelain')).Count -ne 0) {
        throw 'Apply or status changed the destination commit or checkout.'
    }

    $version = Invoke-FixtureAec @('version')
    if ([string]::IsNullOrWhiteSpace($version)) {
        throw 'AEC version returned no version.'
    }
    Write-Output "$SourcePlatform -> ${platform}: both providers attached, received the source skill, and report in_sync (AEC $version)."
} finally {
    foreach ($name in $originalEnvironment.Keys) {
        [Environment]::SetEnvironmentVariable($name, $originalEnvironment[$name], 'Process')
    }
    Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
}
