[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$AecProject,
    [Parameter(Mandatory)] [string]$FixtureBundle
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

function Write-FixtureFile([string]$Path, [string]$Content) {
    $null = [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($Path))
    [System.IO.File]::WriteAllText($Path, $Content, [System.Text.UTF8Encoding]::new($false))
}

function Invoke-FixtureAec {
    & dotnet $AecProject @args
    if ($LASTEXITCODE -ne 0) {
        throw "AEC fixture command failed (exit $LASTEXITCODE): $($args -join ' ')"
    }
}

function Invoke-FixtureGit {
    & git -C $repository @args
    if ($LASTEXITCODE -ne 0) {
        throw "Git fixture command failed (exit $LASTEXITCODE): $($args -join ' ')"
    }
}

$AecProject = (Resolve-Path -LiteralPath $AecProject).Path
$FixtureBundle = [System.IO.Path]::GetFullPath($FixtureBundle)
$sourcePlatform = if ($IsWindows) { 'windows-x64' } elseif ($IsMacOS) { 'macos-arm64' } else {
    throw 'The attachment source fixture requires Windows x64 or macOS ARM64.'
}

# AEC rejects linked path ancestors. Use the physical temporary path on macOS.
$tempRoot = if ($IsMacOS) { '/private/tmp' } else { [System.IO.Path]::GetTempPath() }
$fixtureRoot = Join-Path $tempRoot ('aec-attachment-source-' + [guid]::NewGuid().ToString('N'))
$repository = Join-Path $fixtureRoot 'source-repository'
$environment = @{
    CODEX_HOME = Join-Path $fixtureRoot 'codex-home'
    COPILOT_HOME = Join-Path $fixtureRoot 'copilot-home'
    GIT_CONFIG_GLOBAL = Join-Path $fixtureRoot 'gitconfig'
    GIT_CONFIG_NOSYSTEM = '1'
    GIT_AUTHOR_NAME = 'AEC Attachment Fixture'
    GIT_AUTHOR_EMAIL = 'aec-attachment-fixture@example.invalid'
    GIT_COMMITTER_NAME = 'AEC Attachment Fixture'
    GIT_COMMITTER_EMAIL = 'aec-attachment-fixture@example.invalid'
}
$previousEnvironment = @{}
try {
    foreach ($name in $environment.Keys) {
        $previousEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        [Environment]::SetEnvironmentVariable($name, $environment[$name], 'Process')
    }

    Write-FixtureFile $env:GIT_CONFIG_GLOBAL "[commit]`n    gpgSign = false`n[core]`n    autocrlf = false`n"
    Write-FixtureFile (Join-Path $env:CODEX_HOME 'AGENTS.md') "Source Codex instructions.`n"
    Write-FixtureFile (Join-Path $env:CODEX_HOME 'config.toml') "personality = `"friendly`"`n"
    Write-FixtureFile (Join-Path $env:COPILOT_HOME 'copilot-instructions.md') "Source Copilot instructions.`n"

    Invoke-FixtureAec codex init --repo $repository
    Invoke-FixtureAec copilot init --repo $repository
    # Reproduce the version-6 Codex block recorded in the reported checkout.
    Invoke-FixtureAec chatgpt init --repo $repository
    Invoke-FixtureGit add -- environment/providers
    Invoke-FixtureGit commit -m 'Record source provider baselines'

    Write-FixtureFile (Join-Path $repository 'environment/shared/instructions.md') "Shared attachment instructions.`n"
    # A macOS-origin repository has never enrolled Windows. The Windows
    # destination must create its empty policy itself.
    Write-FixtureFile (Join-Path $repository 'environment/platforms/macos-arm64/policy.md') "Attachment policy for macos-arm64.`n"
    if ($sourcePlatform -ceq 'windows-x64') {
        Write-FixtureFile (Join-Path $repository 'environment/platforms/windows-x64/policy.md') "Attachment policy for windows-x64.`n"
    }
    Write-FixtureFile (Join-Path $repository 'environment/providers/codex/overlay.md') "Codex attachment overlay.`n"
    Write-FixtureFile (Join-Path $repository 'environment/providers/copilot/overlay.md') "Copilot attachment overlay.`n"
    Write-FixtureFile (Join-Path $env:CODEX_HOME 'skills/attachment-example/SKILL.md') @"
---
name: attachment-example
description: Personal skill for the cross-platform attachment fixture.
---

Source personal skill from $sourcePlatform.
"@
    Invoke-FixtureAec skills backup --repo $repository
    Invoke-FixtureGit add -- environment
    Invoke-FixtureGit commit -m 'Author cross-platform attachment instructions'

    # The destination uses the legacy attachment flow before enrolling its own targets.
    foreach ($provider in @('codex', 'copilot')) {
        Invoke-FixtureAec $provider init --repo $repository --enroll-shared
        Invoke-FixtureGit add -- "environment/targets/$sourcePlatform/$provider"
        Invoke-FixtureGit commit -m "Enroll source $provider target for $sourcePlatform"
    }

    $null = [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($FixtureBundle))
    Invoke-FixtureGit bundle create $FixtureBundle HEAD refs/heads/main
    Write-Output "Created $sourcePlatform attachment fixture at $FixtureBundle"
}
finally {
    foreach ($name in $previousEnvironment.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previousEnvironment[$name], 'Process')
    }
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
