# Build, test, and run

Run the examples from the AEC engine checkout unless stated otherwise. Use a
disposable data repository and harness homes to try commands that write.

### Build prerequisites

Install Git and the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
for your architecture. Check `git --version` and `dotnet --list-sdks`. AEC uses
the Git executable from its process's `PATH`.

| Platform | Native AOT prerequisites |
|---|---|
| macOS ARM64 | Install [Xcode Command Line Tools](https://developer.apple.com/documentation/xcode/installing-the-command-line-tools) with `xcode-select --install`, or use full Xcode. |
| Ubuntu 24.04 ARM64 | Install compiler and headers with `sudo apt-get install clang zlib1g-dev`. |
| Windows x64 | Use [x64 PowerShell 7](https://learn.microsoft.com/en-us/powershell/scripting/install/install-powershell-on-windows) and install [Visual Studio Build Tools](https://learn.microsoft.com/en-us/visualstudio/install/workload-component-id-vs-build-tools?view=visualstudio#desktop-development-with-c) with **Desktop development with C++**, MSVC x64/x86, and a Windows SDK. |

The standalone Build Tools suffice on Windows. Put Git for Windows on the
user `Path` even if you use GitHub Desktop. GitHub CLI is optional.

### Clone on Windows

Disable checkout-time line-ending conversion before cloning the engine:

```powershell
gh repo clone ferrywlto/ai-env-as-code -- --config core.autocrlf=false
```

For data repository clones, see the [two-checkout setup](reference.md#sharing-migrated-instructions-between-machines).
Keeping the committed bytes also means avoiding content-changing checkout filters
on managed files.

### Build and install in one step

Each helper builds Native AOT and installs for the current user.

| Platform | Build and install | Custom directory option |
|---|---|---|
| macOS ARM64 | `./scripts/build-and-install-osx-arm64.sh` | `--install-dir /absolute/path/to/bin` |
| Ubuntu Linux ARM64 | `./scripts/build-and-install-linux-arm64.sh` | `--install-dir /absolute/path/to/bin` |
| Windows x64 | `./scripts/build-and-install-win-x64.ps1` | `-InstallDir 'C:\Users\me\Tools\AEC'` |

Use the standalone build or install scripts below if you need only one step.
The installed binary does not require a .NET runtime. The installers refresh
recognized bundled skills before replacing the binary and leave `PATH` alone.
Set `CODEX_HOME` or `COPILOT_HOME` before installation to select custom homes.

### Native AOT on Apple-silicon macOS

```sh
./scripts/build-osx-arm64.sh
./scripts/install-osx-arm64.sh
```

The build writes `artifacts/aec-osx-arm64/aec`. The installer defaults to
`$HOME/.local/bin/aec`.

### Experimental Native AOT build on Ubuntu Linux ARM64

```sh
./scripts/build-linux-arm64.sh
./scripts/install-linux-arm64.sh
```

The build writes `artifacts/aec-linux-arm64/aec` on Ubuntu 24.04 ARM64.
The installer defaults to `$HOME/.local/bin/aec`.

<a id="experimental-native-aot-build-on-windows-x64"></a>

### Native AOT on Windows x64

```powershell
./scripts/build-win-x64.ps1
./scripts/install-win-x64.ps1
```

The build writes `artifacts/aec-win-x64/aec.exe`. The installer defaults to
`$env:LOCALAPPDATA\Programs\AEC\aec.exe`. Use an absolute local-drive path
for `-InstallDir`. The standalone installer needs a working build artifact
but does not require Visual Studio Build Tools.

#### Verify the Windows installation

1. Add `%LOCALAPPDATA%\Programs\AEC` or your custom directory to **Path**
   in **Edit environment variables for your account**.
2. Fully quit and restart Codex. If needed, run `aec codex install` from a new
   terminal to enroll the bundled skill and start a fresh Codex session.
3. In Codex, run `aec version` and `git --version`. AEC 3.4 prints `3.4.0`.

If either command behaves differently in Codex than in your terminal, check
Codex’s default shell and the `Path` available to it. Build and install from
x64 PowerShell 7.

Platform test evidence is listed in the [reference](reference.md#local-harness-verification).

### Codex cannot find a newly installed `aec`

Add the installation directory to the `PATH` inherited by the app, then fully
quit and restart Codex. Opening a new chat in the same process does not refresh
`PATH`. On a Unix shell, for example:

```sh
export PATH="$HOME/.local/bin:$PATH"
aec version
```

Running [`aec upgrade`](reference.md#upgrade) only refreshes bundled guidance
and needs no restart.

### Uninstall

Run the generated helper beside the installer. Rerun the installer to generate
the current filename if your checkout has an older helper.

| Platform | Helper |
|---|---|
| macOS or Linux ARM64 | `./scripts/uninstall-aec.sh` |
| Windows x64 | `./scripts/uninstall-aec.ps1` |

Use `--codex-home ABSOLUTE_PATH` on macOS or Linux, or
`-CodexHome ABSOLUTE_PATH` on Windows, for a custom Codex home.
Set `COPILOT_HOME` for a custom Copilot home. The helper verifies the recorded
paths, removes recognized bundled skills, and then deletes the installed binary
and itself. It preserves runtime instructions and settings, other skills, and
Git data. After installing to a different directory, the helper tracks the new
installation. Remove an obsolete older copy separately.

### Build and try commands

```sh
dotnet build src/Aec/Aec.csproj
dotnet run --project src/Aec/Aec.csproj -- version
dotnet run --project src/Aec/Aec.csproj -- help
```

For other commands, use the syntax in the [command reference](reference.md)
after `dotnet run --project src/Aec/Aec.csproj --`. Set `CODEX_HOME` and
`COPILOT_HOME` to disposable homes before running commands that touch them.

### Test strategy and expected duration

Run tests from the engine root using
`dotnet test tests/Aec.Tests/Aec.Tests.csproj` with the arguments for your scope.

| Scope | Arguments |
|---|---|
| Fast unit tests | `--filter "Category=Unit"` |
| One command suite | `--filter "FullyQualifiedName~PortableCodexBackupCommandTests"` |
| Routine Debug regression | `--filter "Category!=LegacyMigration"` |
| Legacy migration regression | `--filter "Category=LegacyMigration"` |
| Release regression | `--configuration Release` |

Real Git and filesystem tests take longer. Some groups run sequentially
because they alter process-wide settings. Fixtures default to `test-work`
beside the test binaries. Override with `AEC_TEST_TEMP_ROOT` set to an
absolute writable path without symbolic links. Set `TMPDIR` or Windows
`TEMP` as well for subprocess fixtures.

#### Focused real-Git review

Use `Category=PortableReview` for backup, apply, and status, or
`Category=MigrationReview` for migration writes, drift, and retries. For
longer runs, add `--logger "console;verbosity=normal"` and
`--blame-hang --blame-hang-timeout 2m --blame-hang-dump-type none`.
A watchdog abort leaves the workflow incomplete. Add `--logger trx` for
per-test timings.

<a id="routine-regression"></a>
<a id="legacy-migration-and-release-regression"></a>

### Platform smoke tests

Build first, then run the platform smoke script:

```text
./tests/install-osx-arm64.sh
./tests/install-linux-arm64.sh
./tests/install-win-x64.ps1
```

The GitHub Actions smoke workflows are manually dispatched. They use
disposable fixtures and keep the Git-heavy migration rehearsal separate from
portable lifecycle tests. See the [verification record](reference.md#local-harness-verification)
for the latest recorded results.
