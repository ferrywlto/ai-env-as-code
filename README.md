# AI Environment as Code

Version your AI environment with explicit control.

AEC is a local .NET CLI that keeps selected AI-harness instructions in an
explicitly chosen Git data repository. Git history is the source of truth.
Ordinary AEC commands do not fetch or push. The explicit `migrate` command
may fetch and fast-forward its tracked default branch. It never pushes.
Bundled skills can coordinate remote checks and an explicitly approved push
without depending on GitHub or GitLab.

These examples use AEC 3.3. The shared-instruction data format remains `2.0`.
Fresh migrations record it in `.aec-data-format`. Existing repositories can
keep their committed `.aec-version` marker.

## How it works today

```mermaid
flowchart LR
    Runtime[Local harness instructions] -->|Provider backup| Canonical[Canonical files in the selected data repository]
    Canonical -->|review and Git commit| History[(Git history)]
    History -->|Provider apply| Runtime
    Check["Provider status"] -.->|read-only comparison| Runtime
    Check -.->|read-only comparison| Canonical
```

`backup` captures runtime changes and creates its approved commit. `apply`
deploys committed repository content to runtime. `status` only inspects drift.
The commands have separate directions; there is no automatic `sync`.

Portable targets combine instructions for a platform and provider:

```mermaid
flowchart LR
    Shared[Shared instructions] --> Render["aec render"]
    Platform[Current platform policy] --> Render
    Provider[Enrolled provider overlays] --> Render
    Render --> Targets[Portable canonical targets]
    Targets -->|Provider apply| Runtime[Local harness]
```

`render` changes neither runtime nor Git history. Use
[guided init](docs/reference.md#guided-init) to enroll Codex and Copilot.
Their `status` and `apply` commands use enrolled committed targets;
`backup` can attribute a changed instruction section to its source. See
the [backup reference](docs/reference.md#backup) for provider-specific details.

After updating the data checkout on another machine, apply its committed
targets to enrolled Codex and GitHub Copilot CLI homes. For a machine with both
providers enrolled, run:

```sh
aec apply --repo /absolute/path/to/aec-data
aec codex status --repo /absolute/path/to/aec-data
aec copilot status --repo /absolute/path/to/aec-data
```

Look for `in_sync` for each provider. See
[apply to enrolled providers](docs/reference.md#apply-to-enrolled-providers).

See the [architecture diagrams](docs/architecture.md) for current component
boundaries and class relationships, and the [glossary](docs/reference.md#glossary)
for capture, preflight, target, preview and fixture.

## Manage personal skills

Keep one personal skill collection in Git for Codex and GitHub Copilot CLI.

| Command | What it does |
|---|---|
| `aec skills backup --repo ABSOLUTE_PATH` | Collects installed personal skills in `environment/skills/` for review and commit. |
| `aec skills apply --repo ABSOLUTE_PATH` | Installs the committed collection into the existing personal skill directories. AEC asks before replacing existing skill copies. |
| `aec skills audit --repo ABSOLUTE_PATH` | Checks for missing files linked from installed skills outside their skill directories. |

Review and commit the collection after backup, then run `skills apply` and
`skills audit` on the destination machine. See the [personal skills reference](docs/reference.md#personal-skills)
for duplicate handling and audit coverage.

## Where should an instruction go?

```mermaid
flowchart TD
    Rule[One instruction] --> Scope{Who should follow it?}
    Scope -->|Every enrolled harness| Shared[Shared instructions]
    Scope -->|This platform's paths or OS rules| Platform[Platform policy]
    Scope -->|Only Codex or only Copilot| Provider[Provider overlay]
```

For example, “ask before committing” is shared; local paths are platform
policy; a Codex model choice belongs to its overlay. AEC does not classify
existing instructions for you. Review and commit all three sources:

```text
environment/shared/instructions.md
environment/platforms/<current-platform>/policy.md
environment/providers/<selected-provider>/overlay.md
```

Run guided setup against an empty directory or an existing AEC data repository:

```text
aec init --repo ABSOLUTE_PATH
```

AEC checks the default Codex and Copilot homes, including overrides from
`CODEX_HOME` and `COPILOT_HOME`. For an empty directory, choose which harnesses
to enroll, edit the prepared instruction sources, review the captured personal
skills in `environment/skills/`, and rerun init. Review the listed files before
approving the setup commit. For an existing repository, init offers to prepare
missing targets for review. When setup finishes, init applies committed
current-platform targets and personal skills. It asks for confirmation before
replacing local skill directories. See the [setup guide](docs/reference.md#guided-init).
If both harnesses already use another checkout, see how to
[switch data repositories after guided init](docs/reference.md#switch-data-repositories-after-guided-init).

For an existing 1.x repository, the explicitly authorized
`aec migrate 2.0 --repo ABSOLUTE_PATH` prepares sources, waits for exact `DONE`,
commits targets, applies enrolled providers and verifies status. Close affected
harness sessions and pause other writers throughout migration. Review the
[migration guide](docs/migration.md#interactive-migration-command) and
rehearse with disposable copies before live use.

## Build prerequisites

On each platform, install Git and the .NET 10 SDK and make `git` and `dotnet`
available on `PATH`. AEC launches the Git CLI as a subprocess. On Windows,
install Git for Windows, make `git.exe` available on the PATH inherited by
Codex, and check it with `git --version`. GitHub Desktop is optional.
Use GitHub CLI (`gh`) for the Windows clone command
below or for GitHub operations such as running or viewing Actions workflows.

| Platform | Additional build prerequisites |
|---|---|
| macOS ARM64 | Xcode Command Line Tools (`xcode-select --install`) |
| Ubuntu Linux ARM64 | `clang` and `zlib1g-dev` (`sudo apt-get install clang zlib1g-dev`) |
| Windows x64 | x64 PowerShell 7 and standalone Visual Studio Build Tools with the **Desktop development with C++** workload, MSVC x64/x86 tools, and a Windows SDK |

See the [build prerequisites guide](docs/development.md#build-prerequisites)
for installation details.

## Start on Apple-silicon macOS

From this repository, build and install the self-contained executable for
your user:

```sh
./scripts/build-and-install-osx-arm64.sh
aec version
```

The default executable location is `$HOME/.local/bin/aec`; it must be on the
`PATH` inherited by the local harness. The installer does not use `sudo` or
change your shell profile. It refreshes enrolled bundled AEC skills for both
harnesses. Set `CODEX_HOME` or `COPILOT_HOME` before running the installer if
you use custom homes. Then follow the guided setup above.

Configure a Git remote if you want to share your data repository across
machines. Review changes and history before pushing.
For clones, the skill checks the tracked remote and default branch before a
canonical change or runtime apply. See the [two-checkout workflow](docs/reference.md#sharing-migrated-instructions-between-machines)
and [detailed reference](docs/reference.md) for other providers, paths and installation options.

Provider-specific init checks that the implicit Codex and Copilot homes select
the same repository. When using a custom-home flag, pass the same `--repo`
checkout for both harnesses.

## Build and install on Linux or Windows

On Windows, clone the AEC source repository with automatic line-ending
conversion disabled.

```powershell
gh repo clone ferrywlto/ai-env-as-code -- --config core.autocrlf=false
```

Run the helper for your platform from the source checkout, then run
`aec version` to confirm the installed executable.

| Platform | Build and install |
|---|---|
| Linux ARM64 | `./scripts/build-and-install-linux-arm64.sh` |
| Windows x64 (PowerShell 7) | `./scripts/build-and-install-win-x64.ps1` |

On Windows, add the install directory to your user PATH, fully restart Codex,
and ask the `$aec` skill to run `aec version`. Follow the
[Windows verification steps](docs/development.md#verify-the-windows-installation)
for the default install path and Git check.

## What has been verified

| Local harness | macOS | Windows x64 | Linux ARM64 |
|---|---|---|---|
| Codex | ✓ User-verified on two Macs | AEC skill version check | ✓ User-verified |
| GitHub Copilot CLI | ✓ User-verified on two Macs | `aec version` check | ✓ User-verified |
| Claude and Gemini | ⚠ Not implemented | ⚠ Not implemented | ⚠ Not implemented |

Ferry verified AEC 3.2 with Codex and GitHub Copilot CLI on two Macs and on
Linux ARM64. The Windows hands-on checks covered executable invocation and
Git discovery in Codex. Linux ARM64 and Windows x64 also passed automated native build,
install, and lifecycle smoke checks. See the [verification details](docs/reference.md#local-harness-verification)
and [3.2 smoke results](https://github.com/ferrywlto/ai-env-as-code/issues/35).

## Product roadmap

```mermaid
timeline
    section Delivered
        1.x : Codex environment in Git
        1.4 alpha : Copilot CLI instructions
    section Merged, release pending
        2.0 : Shared instructions and migration
    section In development
        3.0 Part 1 : Provider-first CLI
        3.0 Part 2 : Personal skills across Codex and Copilot CLI
        3.1 alpha : Personal skill dependency audit
        3.2 : One apply command for enrolled providers
        3.3 : Guided setup improvements and a clearer data format marker
    section Planned
        Later : Gemini and Claude integration
```

[Part 1](https://github.com/ferrywlto/ai-env-as-code/issues/3) aligns existing
commands, installers, and bundled guidance around explicit providers.
[Part 2](https://github.com/ferrywlto/ai-env-as-code/issues/24) adds the shared
personal skill collection.

## Read more

- [Shared-instruction design](docs/shared-instructions-design.md): ownership,
  enrollment, rendering, and safe directional flows.
- [Detailed reference](docs/reference.md): commands, workflows and release history.
- [Migration guide](docs/migration.md): migration steps and safety requirements.
- [Build and test guide](docs/development.md): platform builds, tests and troubleshooting.
- [Implementation checklist](IMPLEMENTATION_CHECKLIST.md): current work and open gates.
- [Landing page](docs/index.html).

AEC is licensed under [AGPL-3.0](LICENSE). If it helps you, please consider
citing [@ferrywlto](https://github.com/ferrywlto) or
[buying me a coffee](https://www.paypal.com/paypalme/ferrywlto). ☕️
