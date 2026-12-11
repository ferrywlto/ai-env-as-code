# AI Environment as Code

AEC is a local .NET CLI for keeping Codex and GitHub Copilot CLI instructions
and personal skills in a Git data repository. Git history is the source of truth.

**AEC 3.4** uses shared-instruction data format `2.0`. Fresh migrations write
`.aec-data-format`. Existing repositories can keep a committed
`.aec-version`. See the [migration guide](docs/migration.md#data-format-marker).

## Build and install

Install Git and the .NET 10 SDK, then follow the
[platform prerequisites](docs/development.md#build-prerequisites). On Windows,
use the [clone instructions](docs/development.md#clone-on-windows) to preserve
the exact bytes AEC verifies.

| Platform | Run from the source checkout |
|---|---|
| macOS ARM64 | `./scripts/build-and-install-osx-arm64.sh` |
| Linux ARM64 | `./scripts/build-and-install-linux-arm64.sh` |
| Windows x64 (PowerShell 7) | `./scripts/build-and-install-win-x64.ps1` |

Run `aec version` to check the installed executable. If a harness cannot find
it, see [installation troubleshooting](docs/development.md#codex-cannot-find-a-newly-installed-aec).

## Set up a data repository

```sh
aec init --repo /absolute/path/to/aec-data
```

Guided setup starts from an empty directory or attaches to an existing AEC
repository. On the first machine, review the proposed instructions and captured
skills before approving the setup commit. When setup completes, AEC applies
committed targets and personal skills to the attached harnesses.

- [Guided setup and switching repositories](docs/reference.md#guided-init)
- [Upgrade a 1.x data repository](docs/migration.md#interactive-migration-command)

## How it works

```mermaid
flowchart LR
    Sources["Shared instructions, platform policy, provider overlay"] -->|render| Target["Portable target"]
    Target -->|review and commit| Git[(Git history)]
    Git -->|apply| Runtime["Local harness"]
    Runtime -->|backup| Sources
    Runtime -.->|status compares| Git
```

Use [`aec apply`](docs/reference.md#apply-to-enrolled-providers) to deploy
committed changes and [provider status](docs/reference.md#status) to check for
`in_sync`. The [personal skills commands](docs/reference.md#personal-skills)
back up, apply, and audit a shared skill collection.

## Product roadmap

AEC supports Codex and GitHub Copilot CLI. Claude and Gemini are planned.
See the [implementation checklist](IMPLEMENTATION_CHECKLIST.md) for current work.

## Read more

- [Command reference](docs/reference.md)
- [Platform verification](docs/reference.md#local-harness-verification)
- [Architecture](docs/architecture.md)
- [Project website](https://ferrywl.to/ai-env-as-code/)

AEC is licensed under [AGPL-3.0](LICENSE). If it helps you, please consider
citing [@ferrywlto](https://github.com/ferrywlto) or
[buying me a coffee](https://www.paypal.com/paypalme/ferrywlto). ☕️
