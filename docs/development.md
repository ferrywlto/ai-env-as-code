# Build, test, and run

Use these commands from the engine repository root unless stated otherwise.
See the [command reference](reference.md) for AEC usage.

### Build prerequisites

On every build platform, install [Git](https://git-scm.com/install/) and make
`git` available on `PATH`. AEC launches the Git CLI as a subprocess for data
repository operations, and the integration tests use it too. On Windows,
install Git for Windows and make `git.exe` available on the PATH inherited by
Codex. GitHub Desktop is optional. Install the
[.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) for
your machine's architecture. Run `git --version` and `dotnet --list-sdks`
to confirm that the tools are available and that a 10.0 SDK is installed.

[GitHub CLI (`gh`)](https://docs.github.com/en/github-cli/github-cli/about-github-cli#installing-github-cli)
runs the Windows clone command below and is also useful for optional GitHub
operations such as inspecting Actions runs. AEC uses the separate `git`
executable.

| Platform | Native build prerequisites |
|---|---|
| macOS ARM64 | Install the [Xcode Command Line Tools](https://developer.apple.com/documentation/xcode/installing-the-command-line-tools) with `xcode-select --install`. A full Xcode installation also provides these tools. |
| Ubuntu Linux ARM64 | Install the native compiler and development headers on Ubuntu 24.04 with `sudo apt-get install clang zlib1g-dev`. |
| Windows x64 | Run the build and install scripts in [x64 PowerShell 7](https://learn.microsoft.com/en-us/powershell/scripting/install/install-powershell-on-windows) (`pwsh`). Install the standalone [Visual Studio Build Tools](https://learn.microsoft.com/en-us/visualstudio/install/workload-component-id-vs-build-tools?view=visualstudio#desktop-development-with-c) with the **Desktop development with C++** workload. Keep its default components selected and verify that the MSVC x64/x86 tools and a Windows SDK are included. |

The standalone Visual Studio Build Tools can be installed independently of
the Visual Studio IDE.

### Clone on Windows

Clone the AEC source repository with automatic line-ending conversion
disabled.

```powershell
gh repo clone ferrywlto/ai-env-as-code -- --config core.autocrlf=false
```

Use the same flag when cloning a GitHub-hosted AEC data repository on Windows.
Replace `OWNER/REPO` with the repository name.

```powershell
gh repo clone OWNER/REPO -- --config core.autocrlf=false
```

GitHub CLI forwards the arguments after `--` to Git. Git saves the setting in
the new repository before the first checkout.

### Test strategy and expected duration

```mermaid
flowchart LR
    Change["Every change"] --> Unit["Fast unit scope"]
    Unit --> Focused["Affected command scope"]
    Focused --> Routine["Routine Debug regression<br/>before push"]
    Focused --> Legacy["Legacy migration regression<br/>when migration changes"]
    Routine --> Release["Full Release regression<br/>before release"]
```

Run the fast unit suite after each edit. It runs in memory without Git.

```bash
dotnet test tests/Aec.Tests/Aec.Tests.csproj --filter "Category=Unit"
```

Run the affected integration tests before review and the routine Debug suite
before pushing. Run the legacy migration group when changing migration
behavior and the full Release suite before publishing. Full run times vary,
and the default console logger may stay quiet until the final summary.

<details>
<summary>Why full tests take longer</summary>

Integration tests use real Git repositories and check filesystem safety. Some
groups run sequentially because they change process-wide settings. See
[historical regression runs](https://github.com/ferrywlto/ai-env-as-code/blob/9b4ad529f07f38639304270f3198ba21579853b0/IMPLEMENTATION_CHECKLIST.md).

Managed test fixtures default to the `test-work` directory next to the test
binaries. Set `AEC_TEST_TEMP_ROOT` to an absolute, writable path without symbolic
links to override it. Set `TMPDIR` (or `TEMP` on Windows) to also direct the test
runner and its subprocesses to a particular temporary directory.

The production project uses only the .NET Base Class Library; tests use xUnit
without a coverage dependency.

</details>

To run a focused integration group, filter by test class.

```bash
# One affected command suite
dotnet test tests/Aec.Tests/Aec.Tests.csproj \
  --filter "FullyQualifiedName~PortableCodexBackupCommandTests"

# Broader migration and two-checkout rehearsals
dotnet test tests/Aec.Tests/Aec.Tests.csproj -c Release \
  --filter "FullyQualifiedName~LegacyMigrationTests|FullyQualifiedName~GitRoundTripTests"
```

#### Focused real-Git review

Choose `PortableReview` for ordinary Codex and Copilot backup, apply, and
status. Choose `MigrationReview` for exact migration commits, filter suppression,
signing failure, concurrent runtime drift, and scaffold retry.

```bash
(
  set -e
  review_category=PortableReview # Change to MigrationReview for migration.
  fixture_dir="$(mktemp -d "$(pwd -P)/.aec-review.XXXXXX")"
  trap 'rm -rf -- "$fixture_dir"' EXIT
  TMPDIR="$fixture_dir/" AEC_TEST_TEMP_ROOT="$fixture_dir" \
    dotnet test tests/Aec.Tests/Aec.Tests.csproj --filter "Category=$review_category" \
    --logger "console;verbosity=normal" \
    --blame-hang --blame-hang-timeout 2m --blame-hang-dump-type none
)
```

Prepend `/usr/bin/time -p` to the `dotnet test` invocation on macOS to measure
wall time. Add `--logger trx` to save per-test timings in the test results
directory. The inactivity guard aborts an unresponsive run. See the
[coverage map](https://github.com/ferrywlto/ai-env-as-code/blob/9b4ad529f07f38639304270f3198ba21579853b0/IMPLEMENTATION_CHECKLIST.md#focused-real-git-regression-checks)
for the selected checks and measured times.

#### Routine regression

The routine suite covers current commands and Git-free migration tests.

```bash
# Before push
dotnet test tests/Aec.Tests/Aec.Tests.csproj \
  --filter "Category!=LegacyMigration" \
  --blame-hang \
  --blame-hang-timeout 2m \
  --blame-hang-dump-type none
```

#### Legacy migration and release regression

The legacy group exercises the 1.x to 2.0 migration with real Git fixtures,
including public-command recovery. An unfiltered test run includes both
groups.

```bash
# When changing legacy migration
dotnet test tests/Aec.Tests/Aec.Tests.csproj \
  --filter "Category=LegacyMigration" \
  --blame-hang \
  --blame-hang-timeout 2m \
  --blame-hang-dump-type none

# Before release
dotnet test tests/Aec.Tests/Aec.Tests.csproj \
  --configuration Release \
  --blame-hang \
  --blame-hang-timeout 2m \
  --blame-hang-dump-type none
```

### Build and try commands

Use class-name filters above for focused testing. Replace example paths below
with your own. Set `CODEX_HOME` and `COPILOT_HOME` to your fixture homes before
trying `upgrade`. Provider `backup` copies runtime changes into the data
repository, and provider `apply` updates runtime files from committed content.

```bash
dotnet build src/Aec/Aec.csproj
dotnet run --project src/Aec/Aec.csproj -- version
dotnet run --project src/Aec/Aec.csproj -- help
dotnet run --project src/Aec/Aec.csproj -- upgrade
dotnet run --project src/Aec/Aec.csproj -- codex install --home /absolute/path/to/codex-home
dotnet run --project src/Aec/Aec.csproj -- codex uninstall --home /absolute/path/to/codex-home
dotnet run --project src/Aec/Aec.csproj -- codex init \
  --repo /absolute/path/to/new-data-repository \
  --home /absolute/path/to/codex-home
dotnet run --project src/Aec/Aec.csproj -- chatgpt init \
  --repo /absolute/path/to/data-repository
dotnet run --project src/Aec/Aec.csproj -- codex status \
  --repo /absolute/path/to/data-repository \
  --home /absolute/path/to/codex-home
dotnet run --project src/Aec/Aec.csproj -- codex backup \
  --repo /absolute/path/to/data-repository \
  --home /absolute/path/to/codex-home
dotnet run --project src/Aec/Aec.csproj -- codex apply \
  --repo /absolute/path/to/data-repository \
  --home /absolute/path/to/codex-home
```

### Build and install in one step

Run the helper for your platform after installing the [build prerequisites](#build-prerequisites).
It runs the existing build script, then runs the installer if the build succeeds.
Omit the optional directory argument to use the installer’s default destination.

| Platform | Default install | Custom install directory |
|---|---|---|
| macOS ARM64 | `./scripts/build-and-install-osx-arm64.sh` | `./scripts/build-and-install-osx-arm64.sh --install-dir "/absolute/path/to/bin"` |
| Linux ARM64 | `./scripts/build-and-install-linux-arm64.sh` | `./scripts/build-and-install-linux-arm64.sh --install-dir "/absolute/path/to/bin"` |
| Windows x64 (PowerShell) | `./scripts/build-and-install-win-x64.ps1` | `./scripts/build-and-install-win-x64.ps1 -InstallDir 'C:\Users\me\Tools\AEC'` |

### Experimental Native AOT build on Windows x64

Windows builds are experimental. The [local harness verification](reference.md#local-harness-verification)
table records the scope of hands-on checks. After installing the
[build prerequisites](#build-prerequisites) and
[cloning on Windows](#clone-on-windows), run the build script in x64
PowerShell 7:

```powershell
./scripts/build-win-x64.ps1
```

The build writes `artifacts/aec-win-x64/aec.exe`.

<details>
<summary>Windows build and verification evidence</summary>

The manual-only
`.github/workflows/windows-smoke.yml` workflow builds it on a Windows x64
runner, checks `aec.exe version` and `aec.exe help`, and tests the isolated
installer/uninstaller plus both providers' portable lifecycle. The 2.0 script
uses reviewed sources, separate provider enrollment/target commits, directional
backup/apply/status checks, and shared rendering of both enrolled targets.
Uninstall preserves the applied authored sections, data files, and Copilot's
runtime/config/skill. See [the lifecycle diagram](architecture.md#platform-lifecycle-verification-boundary).

The updated Windows 2.0 sequence passed in
[run 40201089188](https://github.com/ferrywlto/ai-env-as-code/actions/runs/40201089188)
at `8878d04`: lifecycle tests 110/110, migration rehearsal 1/1, Native AOT build,
version/help, and the complete isolated installer lifecycle. Neither test scope
skipped tests. This is Windows runner/native proof, not real-harness verification.
The [earlier run](https://github.com/ferrywlto/ai-env-as-code/actions/runs/40141526871)
failed two clone-attachment tests; preserving committed bytes before clone checkout
resolved them without weakening production checks. See the [historical checklist](https://github.com/ferrywlto/ai-env-as-code/blob/9b4ad529f07f38639304270f3198ba21579853b0/IMPLEMENTATION_CHECKLIST.md) for detailed evidence.
The workflow keeps the Git-heavy migration
rehearsal separate with a two-minute hang guard; smaller tests retain 30 seconds.

</details>

Install it for the current user. The default location is
`$env:LOCALAPPDATA\Programs\AEC\aec.exe`:

```powershell
.\scripts\install-win-x64.ps1
```

To choose another location, pass an absolute local-drive `-InstallDir`:

```powershell
.\scripts\install-win-x64.ps1 -InstallDir 'C:\Users\me\Tools\AEC'
```

Installation is idempotent, does not modify `PATH` or PowerShell execution
policy, and generates `scripts/uninstall-aec-win-x64.ps1` beside the installer.
If you change install directories, the old binary stays in place; the helper
tracks only the latest installation, so remove an unused older copy yourself.
Once you have a working build artifact, the standalone installer can install
it without the Visual Studio Build Tools.

#### Verify the Windows installation

1. In Windows **Edit environment variables for your account**, add
   `%LOCALAPPDATA%\Programs\AEC` to your user `Path`, or use the directory
   you passed to `-InstallDir`.
2. Fully quit and restart Codex. If the bundled skill has yet to be enrolled,
   run `aec codex install` from a new terminal after adding AEC to your PATH,
   then start a fresh Codex session.
3. Ask Codex to use `$aec` to run `aec version`. Ask it to run
   `git --version` in its shell as well, including if you use GitHub Desktop.
   Both commands should print their versions. See the
   [Windows x64 verification evidence](https://github.com/ferrywlto/ai-env-as-code/issues/39#issuecomment-7567981924).

Run the generated uninstaller by its explicit path:

```powershell
.\scripts\uninstall-aec-win-x64.ps1
.\scripts\uninstall-aec-win-x64.ps1 -CodexHome 'C:\Users\me\.codex'
```

It verifies the exact installed binary and helper paths before removing both
bundled skill enrollments. When both operations succeed, it removes the binary
and helper. Set `COPILOT_HOME` to select a custom Copilot home. Runtime
instructions, settings, unrelated skills, and Git data are preserved.

### Experimental Native AOT build on Ubuntu Linux ARM64

On ARM64 Ubuntu 24.04, install the [build prerequisites](#build-prerequisites),
then run the build script from any directory:

```sh
/absolute/path/to/ai-env-as-code/scripts/build-linux-arm64.sh
```

The build writes `artifacts/aec-linux-arm64/aec`. Ferry reported verifying
AEC 3.2 with Codex and GitHub Copilot CLI on Linux ARM64. See the
[local harness verification](reference.md#local-harness-verification) table.

<details>
<summary>Linux build and verification evidence</summary>

The manual-only `.github/workflows/linux-arm64-smoke.yml` workflow builds on an
Ubuntu 24.04 ARM64 runner, checks `aec version` and `aec help`, and exercises the
isolated installer plus both providers' portable 2.0 lifecycle. The sequence is
shown in the [lifecycle diagram](architecture.md#platform-lifecycle-verification-boundary):
reviewed sources, separate enrollment/target commits, apply/status, exact-path
single-section backup, digest refresh, and both-target repository-only render.
Uninstall preserves the last-applied authored sections, all data files (including
unapplied render changes), and the other provider's runtime/config/skill.

The workflow runs focused lifecycle tests and a separate, two-minute-bounded
legacy migration rehearsal before the native build. The updated 2.0 sequence
[passed on Linux ARM64](https://github.com/ferrywlto/ai-env-as-code/actions/runs/40218058322)
at `85fbd19`: lifecycle 110/110, migration 1/1, Native AOT build, version/help,
and the complete isolated installer lifecycle. Neither test scope skipped tests.
This is Linux ARM64 runner/native proof; local macOS checks alone would not be.
The [historical runner pass](https://github.com/ferrywlto/ai-env-as-code/actions/runs/36283284376)
covers the older single-file Copilot flow, not this update. Neither is proof of
actual Codex/Copilot harness integration.

</details>

After building, install the executable for the current user:

```sh
./scripts/install-linux-arm64.sh
```

The default target is `$HOME/.local/bin/aec`. To use another absolute directory:

```sh
./scripts/install-linux-arm64.sh --install-dir /absolute/path/to/bin
```

Installation is idempotent and does not change `PATH` or shell profiles. A
custom directory produces a warning because the `$aec` skill finds `aec`
through the `PATH` inherited by Codex. The installer generates
`scripts/uninstall-aec-linux-arm64.sh` beside itself; run that exact path to
remove the enrolled AEC skills before deleting the installed binary and helper:

```sh
./scripts/uninstall-aec-linux-arm64.sh
./scripts/uninstall-aec-linux-arm64.sh --codex-home /absolute/path/to/.codex
```

The helper verifies its own generated path and the installed executable digest.
Set `COPILOT_HOME` to select a custom Copilot home. The helper preserves runtime
instructions, settings, unrelated skills, and Git data. A skill removal error
leaves the executable and helper in place.

### Native AOT on Apple-silicon macOS

On Apple-silicon macOS, install the [build prerequisites](#build-prerequisites),
then run the build script:

```bash
./scripts/build-osx-arm64.sh
```

The build writes `artifacts/aec-osx-arm64/aec`. Scripts locate the repository
from their own location, so they also work when invoked from another directory.

<details>
<summary>macOS build and verification evidence</summary>

The manual-only `.github/workflows/macos-arm64-smoke.yml` workflow uses a
macOS 15 ARM64 runner to build the Native AOT executable, check `aec version`
and `aec help`, and exercise the isolated installer/uninstaller plus both
providers' portable lifecycle. The script commits the reviewed sources, enrolls
and commits one target at a time, then checks apply/status, single-section
backup, digest refresh, idempotence, and repository-only rendering. Legacy
canonical files and unrelated Codex/Copilot configuration remain intact.

The [earlier macOS run](https://github.com/ferrywlto/ai-env-as-code/actions/runs/36283284718)
passed the previous lifecycle; it is not verification of this updated 2.0 sequence.
The updated sequence passed locally through the freshly built Native AOT artifact
on 2026-10-24. After an approved retry with local socket permission, the separated
managed scopes also passed: 110 focused lifecycle tests and one legacy migration
rehearsal. See the [historical checklist](https://github.com/ferrywlto/ai-env-as-code/blob/9b4ad529f07f38639304270f3198ba21579853b0/IMPLEMENTATION_CHECKLIST.md) for recorded verification.
See [the verification boundary](architecture.md#platform-lifecycle-verification-boundary).
The Git-heavy migration rehearsal runs separately with a two-minute hang guard;
smaller focused tests retain 30 seconds. A watchdog abort is not a passing run
or proof of a product deadlock.
The workflow never reads the personal AEC data repository. Hands-on macOS
checks are recorded in the [local harness verification](reference.md#local-harness-verification)
table.

</details>

After a successful build, install it for the current user:

```bash
./scripts/install-osx-arm64.sh
```

The default target is `$HOME/.local/bin/aec`. An explicit absolute directory can
be selected instead:

```bash
./scripts/install-osx-arm64.sh --install-dir /absolute/path/to/bin
```

When the selected directory differs from `$HOME/.local/bin`, installation continues
but prints a warning because the `$aec` skill invokes `aec` through Codex's `PATH`.
Make the directory available to Codex, restart Codex, and verify `aec help`.

The installer never uses `sudo` or changes shell profiles or `PATH`. If
`$HOME/.local/bin` is not already on `PATH`, configure the shell yourself, for
example:

```bash
export PATH="$HOME/.local/bin:$PATH"
```

### Codex cannot find a newly installed `aec`

Codex inherits its `PATH` when the app starts. Therefore, if `aec` was installed
or its directory was added to `PATH` while Codex was already running, Codex can
report that `aec` is unavailable even though a new terminal can execute it. Fully
quit and restart Codex, then run `aec help` again. Starting a new task is not
enough because it stays in the existing app process.

This restart is only for executable discovery. Refreshing bundled guidance
through `aec upgrade` needs no Codex restart or new task.

After building, validate both the default and custom installation behavior with:

```bash
./tests/install-osx-arm64.sh
```

The installed Native AOT executable does not require .NET. To upgrade, update the
source checkout and rerun the build and installer scripts. The installer runs
`aec upgrade` for both selected harness homes. Set `CODEX_HOME` or `COPILOT_HOME`
before running it if you use custom homes. The installer checks enrolled bundled
guidance before replacing the executable, and it refreshes skills on an identical
reinstall as well. Run `aec upgrade` separately to refresh skills without
reinstalling the executable.

The macOS ARM64 installer generates `scripts/uninstall-aec.sh` in the same folder
as `scripts/install-osx-arm64.sh`. Run it by its explicit path, so it can safely
remove itself after both skill removal commands succeed:

```bash
./scripts/uninstall-aec.sh
```

For a non-default Codex home, pass its absolute path:

```bash
./scripts/uninstall-aec.sh --codex-home /absolute/path/to/.codex
```

The script verifies and calls the exact binary selected by the latest
installation. It removes the recognized bundled AEC skill files from both
harnesses before deleting the binary and helper. Set `COPILOT_HOME` to select
a custom Copilot home. Runtime instructions, settings, unrelated skills, and Git
data are preserved. Reinstalling in a new directory points the helper to the new
binary. An older binary remains available for manual removal.

