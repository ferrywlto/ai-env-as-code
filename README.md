# AI Environment as Code

Version your AI environment with explicit control.

AEC is a local .NET CLI that keeps selected AI-harness instructions in an
explicitly chosen Git data repository. Git history is the source of truth.
Ordinary AEC commands do not fetch or push. The explicit `migrate` command
may fetch and fast-forward its tracked default branch. It never pushes.
Bundled skills can coordinate remote checks and an explicitly approved push
without depending on GitHub or GitLab.

These examples use the v3 development CLI. The data migration target is still
`2.0`.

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

`render` changes neither runtime nor Git history. `init --enroll-shared`
creates one target from reviewed, committed sources without deploying or
committing it. Codex and Copilot `status` and `apply` use enrolled committed
targets; `backup` can attribute a changed instruction section to its source.
See the [backup reference](docs/reference.md#backup) for provider-specific details.
Ordinary provider `init` retains its provider-specific flow.

After updating the data checkout on another machine, use
`aec apply --repo ABSOLUTE_PATH` in AEC 3.2 to deploy to its enrolled Codex and
Copilot homes in one pass. Verify the providers individually with their
`status` commands. See [apply to enrolled providers](docs/reference.md#apply-to-enrolled-providers).

See the [architecture diagrams](docs/architecture.md) for current component
boundaries and class relationships, and the [glossary](docs/reference.md#glossary)
for capture, preflight, target, preview and fixture.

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

For an existing 1.x repository, the explicitly authorized
`aec migrate 2.0 --repo ABSOLUTE_PATH` prepares sources, waits for exact `DONE`,
commits targets, applies enrolled providers and verifies status. Close affected
harness sessions and pause other writers throughout migration. Review the
[migration guide](docs/migration.md#interactive-migration-command) and
rehearse with disposable copies before live use.

## Start on Apple-silicon macOS

You need Git, the .NET 10 SDK, and Xcode Command Line Tools to build. From this
repository, build and install the self-contained executable for your user:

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

## What has been verified

| Local harness | macOS | Windows x64 | Linux ARM64 |
|---|---|---|---|
| Codex | ✓ User-verified instructions | ⚠ Not real-harness verified | ⚠ Not real-harness verified |
| GitHub Copilot | ✓ User-verified instructions | ⚠ Alpha; not real-harness verified | ⚠ Alpha; not real-harness verified |
| Claude and Gemini | ⚠ Not implemented | ⚠ Not implemented | ⚠ Not implemented |

Ferry verified AEC-managed instructions with both local harnesses on a second
Mac. See [#4](https://github.com/ferrywlto/ai-env-as-code/issues/4) and
[verification details and historical runs](docs/reference.md#local-harness-verification).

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
    section Planned
        Later : Gemini and Claude integration
```

[Part 1](https://github.com/ferrywlto/ai-env-as-code/issues/3) aligns existing
commands, installers, and bundled guidance around explicit providers.
Part 2 backs up personal skills from existing Codex and Copilot CLI skill
directories into one Git collection and applies the committed collection to
those directories. Review duplicate names during backup, then commit the
chosen versions before applying them. See the
[personal skill commands](docs/reference.md#personal-skills) and
[delivery ticket](https://github.com/ferrywlto/ai-env-as-code/issues/24).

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
