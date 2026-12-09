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

function Invoke-FixtureAec([string[]]$Arguments, [int]$ExpectedExitCode = 0, [string[]]$InputLines = @()) {
    $lines = @($InputLines | & dotnet $AecProject @Arguments 2>&1)
    $diagnostics = @($lines | Where-Object {
        $_ -is [System.Management.Automation.ErrorRecord] -and
        $_.ToString() -notlike 'Provider-specific init is for targeted setup.*'
    })
    if ($LASTEXITCODE -ne $ExpectedExitCode -or ($ExpectedExitCode -ne 0 -and $diagnostics.Count -ne 0)) {
        throw "aec $Arguments returned $LASTEXITCODE, expected ${ExpectedExitCode}. $($lines -join "`n")"
    }
    ($lines | Where-Object { $_ -isnot [System.Management.Automation.ErrorRecord] }) -join "`n"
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
    $policyRelative = "environment/platforms/$platform/policy.md"
    $policyPath = Join-Path $repo $policyRelative
    $expectEmptyPolicy = $platform -ceq 'windows-x64'
    if ($expectEmptyPolicy -and (Test-Path -LiteralPath $policyPath)) {
        throw 'First-time Windows fixture already contains a platform policy.'
    }
    if (-not $expectEmptyPolicy -and -not (Test-Path -LiteralPath $policyPath -PathType Leaf)) {
        throw 'The macOS destination fixture must include its authored platform policy.'
    }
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

        $initArguments = @($name, 'init', '--repo', $repo)
        $prompt = "AEC was bound to $recorded, do you want to use $repo for this local setup? [yes/no]"
        foreach ($inputCase in @(
            @{ Name = 'no'; Lines = @('no') },
            @{ Name = 'EOF'; Lines = @() }
        )) {
            $declined = Invoke-FixtureAec $initArguments -ExpectedExitCode 1 -InputLines $inputCase.Lines
            if ($declined -cne $prompt -or @(Get-ChildItem -LiteralPath $provider.Home -Force).Count -ne 0) {
                throw "$name changed its runtime or printed an unexpected prompt after $($inputCase.Name). $declined"
            }
        }

        $attached = Invoke-FixtureAec $initArguments -InputLines @('yes')
        $expectedAttachment = "${prompt}`nThis machine is now bound to the AEC data repository at $repo."
        if ($attached -cne $expectedAttachment) {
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

    $runtimeBeforeEnrollment = @{}
    foreach ($provider in $providers) {
        foreach ($file in @(Get-ChildItem -LiteralPath $provider.Home -Recurse -File -Force)) {
            $runtimeBeforeEnrollment[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName).Hash
        }
    }

    $enrollmentPaths = @()
    $destinationCommit = $sourceCommit
    foreach ($provider in $providers) {
        $name = $provider.Name
        $targetRelative = "environment/targets/$platform/$name/$($provider.File)"
        $createsPolicy = $expectEmptyPolicy -and $name -ceq 'codex'
        $enrollment = Invoke-FixtureAec @($name, 'init', '--repo', $repo, '--enroll-shared')
        $enrollmentLines = $enrollment -split '\r?\n'
        if ($enrollmentLines -cnotcontains "enrolled $targetRelative" -or
            ($enrollmentLines -ccontains "created $policyRelative") -ne $createsPolicy) {
            throw "Unexpected $name enrollment result. $enrollment"
        }
        if ((Invoke-FixtureGit @('-C', $repo, 'rev-parse', 'HEAD')) -cne $destinationCommit -or
            @(Invoke-FixtureGit @('-C', $repo, 'diff', '--cached', '--name-only')).Count -ne 0) {
            throw "$name enrollment changed Git HEAD or the index."
        }
        if ($expectEmptyPolicy -and [IO.File]::ReadAllBytes($policyPath).Length -ne 0) {
            throw 'The generated Windows platform policy must be an empty file.'
        }

        $runtimeFiles = @(foreach ($runtimeProvider in $providers) {
            Get-ChildItem -LiteralPath $runtimeProvider.Home -Recurse -File -Force
        })
        if ($runtimeFiles.Count -ne $runtimeBeforeEnrollment.Count -or
            @($runtimeFiles | Where-Object {
                (Get-FileHash -LiteralPath $_.FullName).Hash -cne $runtimeBeforeEnrollment[$_.FullName]
            }).Count -ne 0) {
            throw "$name enrollment changed runtime files before review."
        }

        # Review the generated files, then commit only those paths before the next enrollment.
        $generatedPaths = @($targetRelative)
        if ($createsPolicy) {
            $generatedPaths += $policyRelative
        }
        Invoke-FixtureGit (@('-C', $repo, 'add', '--') + $generatedPaths)
        Invoke-FixtureGit @('-C', $repo, '-c', 'user.name=AEC Fixture', '-c',
            'user.email=fixture@example.invalid', '-c', 'commit.gpgsign=false', 'commit', '--quiet', '-m',
            "Enroll destination $name target for $platform")
        $enrollmentPaths += $generatedPaths
        $destinationCommit = Invoke-FixtureGit @('-C', $repo, 'rev-parse', 'HEAD')

        $committedTarget = (Invoke-FixtureGit @('-C', $repo, 'show', "${destinationCommit}:$targetRelative")) -join "`n"
        if ($expectEmptyPolicy -and
            (-not $committedTarget.Contains("<!-- AEC:SOURCE:PLATFORM:BEGIN -->`n`n<!-- AEC:SOURCE:PLATFORM:END -->") -or
             $committedTarget.Contains("Attachment policy for $SourcePlatform."))) {
            throw "The committed $name target does not contain an empty Windows platform section."
        }
    }
    $changedPaths = @(Invoke-FixtureGit @('-C', $repo, 'diff', '--name-only', $sourceCommit, $destinationCommit))
    if ($changedPaths.Count -ne $enrollmentPaths.Count -or
        @(Compare-Object -ReferenceObject $enrollmentPaths -DifferenceObject $changedPaths -CaseSensitive).Count -ne 0) {
        throw "Destination enrollment changed unexpected files: $changedPaths"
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
        $expectedPlatformSection = if ($expectEmptyPolicy) {
            "<!-- AEC:SOURCE:PLATFORM:BEGIN -->`n`n<!-- AEC:SOURCE:PLATFORM:END -->"
        } else {
            "Attachment policy for $platform."
        }
        if ($binding -cne $repo -or
            -not $runtime.Contains($expectedPlatformSection) -or
            $runtime.Contains("Attachment policy for $SourcePlatform.") -or
            -not $runtime.Contains('Shared attachment instructions.') -or
            -not $runtime.Contains($provider.Overlay)) {
            throw "$name runtime does not contain the local binding and expected destination instruction sections."
        }
    }
    if ([IO.File]::ReadAllText((Join-Path $env:CODEX_HOME 'config.toml')) -notmatch '(?m)^personality = "friendly"\s*$') {
        throw 'Codex runtime did not receive the source managed personality.'
    }

    $guided = Invoke-FixtureAec @('init', '--repo', $repo)
    foreach ($provider in $providers) {
        if ($guided -notmatch "(?m)^$($provider.Name): attaching committed target\s*$") {
            throw "Guided init did not use the committed $($provider.Name) target. $guided"
        }
    }
    if ((Invoke-FixtureGit @('-C', $repo, 'rev-parse', 'HEAD')) -cne $destinationCommit -or
        @(Invoke-FixtureGit @('-C', $repo, 'status', '--porcelain')).Count -ne 0) {
        throw 'Guided init changed the committed checkout.'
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
