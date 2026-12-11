# AEC architecture

AEC 3.4 keeps the CLI, the selected Git data repository, and local harness
runtimes separate. Reviewed Git commits are the source of truth for apply.
See the [command reference](reference.md) for user workflows.

## Components

```mermaid
flowchart LR
    CLI["AEC CLI and bundled skills"] -->|init and render| Compose["Compose shared, platform and provider sources"]
    subgraph Data["Git data repository selected by --repo"]
        Generated["Generated platform/provider targets"] --> Commit["Reviewed Git commit"]
        Sources["Authored sources"] --> Commit
        Config["Canonical Codex personality"] --> Commit
    end
    Sources --> Compose
    Compose --> Generated
    Commit --> Status["Status compares local state"]
    Commit --> Apply["Apply committed targets and managed config"]
    Apply --> Runtime["Local Codex and Copilot homes"]
    Runtime --> Status
    Runtime --> Backup["Backup attributes reviewed runtime edits"]
    Backup --> Sources
    Backup -->|regenerate affected targets and commit| Generated
```

| Boundary | Responsibility |
| --- | --- |
| Guided setup | `GuidedInitCommand` discovers the local harnesses, prepares drafts or attaches committed targets, and applies committed content to attached providers when setup completes. Setup can stop for review of sources, targets, personal skills, or a changed local binding. |
| Composition | `SharedEnrollmentCommand` prepares enrollment for one provider. `RenderCommand` regenerates enrolled targets for the current platform through `InstructionSections`. Review and commit generated output before deploying it. |
| Committed input | `CommittedTargetValidator` and `CommittedFileReader` verify the selected commit, index, and worktree provenance. Raw bytes must match the committed blob even when Git's filtered diff reports clean. |
| Runtime | `PortableRuntimeSnapshot` associates the provider, platform, and local binding with the committed target. Commands preserve unrelated files and settings. Codex also manages root `personality`; Copilot instruction handling owns its managed instruction file. |
| Directional writes | Apply reads committed content. Backup attributes instruction edits to one authored section, regenerates affected enrolled targets, and commits the exact changed paths. Status compares the local commit and runtime. Personal skills use their own backup and apply commands. |

The providers' home directories come from their explicit `--home` options
where supported, environment variables, or profile defaults. The implicit-home
attachment check rejects conflicting repository bindings when applicable.
A confirmed attachment writes the local checkout path into the runtime block.
Shared Git history carries the portable target.

## Migration from data format 1.x to 2.0

The [migration guide](migration.md) contains the operator steps. AEC detects
legacy format through validated initialization history and committed legacy
inputs when no format marker exists. Either committed marker can establish
format `2.0`, subject to identical provenance checks. A migration that finds
both names stops. New migrations commit only `.aec-data-format` in the final
step. The marker value is a data format version, independent of CLI metadata.

```mermaid
flowchart TD
    Preflight["Validate history, marker, local bindings and draft edits"]
    Preflight --> Remote["Fetch from tracked default branch and fast-forward when safe"]
    Remote --> Capture["Capture compatible runtime changes and scaffold sections"]
    Capture --> Done{"Reviewed sections and exact DONE?"}
    Done -->|Yes| Sources["Validate and commit authored sources"]
    Sources --> Targets["Regenerate and commit selected targets"]
    Targets --> Apply["Prepare provider reviews, then apply"]
    Apply --> Verify["Verify every selected provider is in_sync"]
    Verify --> Marker["Commit .aec-data-format alone"]
    Done -->|EOF or cancellation| Stop["Inspect retained state before restarting"]
```

| Stage | State and checks |
| --- | --- |
| Preparation | `MigrationPreparation` pins HEAD, validates local harness bindings and reviews eligible dirty sections. Preserve or Overwrite applies to those reviewed drafts. It rechecks repository, index, bindings, and reviewed bytes before remote retrieval. |
| Retrieval | The tracked default branch must be compatible with a fast-forward. Remote queries have a 30-second limit and fetching has a two-minute limit, each with up to one second for cleanup. External Git filters are suppressed within migration without changing user settings. Paths requiring them, managed LFS pointers, enabled fsmonitor and submodules are refused. |
| Capture and scaffold | `MigrationScaffoldCoordinator` captures compatible legacy or partially migrated runtime content before preparing sources. Capture stops when runtime changes conflict with newly retrieved content. Existing files remain unless the reviewed choice authorizes a specific reset. |
| After `DONE` | `MigrationPostDoneCoordinator` commits authored sources and selected targets in order. It advances only to the verified commits returned by each step. All provider apply reviews use the final target HEAD and precede runtime writes. |
| Completion | `MigrationCompletionCommitter` publishes the marker after every selected provider reports `in_sync`. It verifies the marker bytes, staged paths and final commit. |

Migration accepts only local harnesses bound to the selected checkout and
current platform. It may fetch and fast-forward the tracked branch. Publishing
commits remains a separate Git operation.

### Migration concurrency contract

Migration checks state at review, before writes and at Git handoffs. These
checks work alongside the [operating precondition](migration.md#migration-operating-precondition)
to pause other writers. The process spans separate file writes and commits.
A failure can leave captured files, staged changes, commits or a partially
updated runtime. The next run starts at preflight after the operator inspects
and resolves the retained state. There is no automatic rollback or retry.

## Cross-machine boundary

```mermaid
flowchart LR
    First["First checkout"] -->|reviewed push| Remote["Git remote"]
    Remote -->|exact-byte checkout or fast-forward| Second["Second checkout"]
    First -->|apply| A["First local binding"]
    Second -->|confirmed init and apply| B["Second local binding"]
```

Use the [exact-byte checkout workflow](reference.md#sharing-migrated-instructions-between-machines).
Status compares the runtime with the local commit. Check the remote tip
separately when freshness matters.

## Platform lifecycle verification boundary

Managed command tests use disposable data repositories and harness homes.
Platform smoke runs build a Native AOT executable, then exercise isolated
installation, migration, apply, backup, render and uninstall. Checkout fidelity,
runtime preservation and exact commit paths are checked in those fixtures.
Real-harness verification is tracked separately in the
[platform evidence](development.md).
