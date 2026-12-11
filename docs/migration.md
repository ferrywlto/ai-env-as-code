# Migration to AEC data format 2.0

Use AEC 3.4 to move an existing 1.x data repository to the shared-instruction
layout. The CLI version and data format version are independent. For routine
attachment of an existing 2.0 repository, use [guided init](reference.md#guided-init).

## Migration operating precondition

Close affected harness sessions and pause other writers to the data checkout
and its managed runtime files. Run migration from a separate terminal and edit
in a plain editor. Keep other writers paused through completion. Rehearse on
disposable copies before using real data.

## Interactive migration command

```sh
aec migrate 2.0 --repo ABSOLUTE_PATH
```

1. **Review the starting state.** AEC checks the current format, confirmed local
   harness bindings, draft files and tracked default branch. It may fetch and
   fast-forward. Publishing commits is a separate Git operation.
2. **Review existing draft edits.** If prompted, type `Preserve` to keep
   eligible edits or `Overwrite` to empty those files for refilling. There is
   no default. Overwrite can permanently discard uncommitted edits. Unrelated
   or staged changes can still stop migration.
3. **Edit the prepared sources.** Classify each instruction yourself. Use
   `environment/shared/instructions.md` for common rules,
   `environment/platforms/<platform>/policy.md` for OS or machine rules, and
   `environment/providers/<provider>/overlay.md` for harness-specific rules.
4. **Review the edits, then type exactly `DONE`.** AEC validates and commits
   the sources and targets, applies to the selected harnesses, and checks their
   status. Once every selected provider is `in_sync`, AEC commits only the
   marker containing `2.0` followed by a newline.

Migration selects existing local bindings for the chosen checkout and current
platform. It preserves unrelated settings, manual backups and Git history.
See [architecture](architecture.md#migration-from-data-format-1x-to-20) for
provenance, stage boundaries and the constraints on remote retrieval.

## Data format marker

Fresh migrations create `.aec-data-format`. Existing repositories can keep a
committed `.aec-version` containing `2.0`. Migration stops if both marker names
are present or if a marker is uncommitted, staged, missing from the worktree,
or different from its committed bytes.

To adopt the new filename, first upgrade every machine using the data
repository to AEC 3.3 or later. From a clean data checkout, run:

```sh
git mv .aec-version .aec-data-format
git diff --cached --find-renames -- .aec-version .aec-data-format
```

Review the staged rename and commit it. The marker contents stay `2.0` followed
by a newline.

## If migration stops

EOF or cancellation at a prompt stops the run. If Ctrl+C does not release
a pending read, press Enter. Other input at the final prompt keeps it waiting
for exactly `DONE`.

Inspect the Git status and recent commits, plus the managed runtime files
and provider status. A stopped run can leave edits, staged changes, commits
or a partial apply. Resolve any uncommitted marker before starting again.
A new invocation starts at preflight and may prompt for Preserve or Overwrite
again.

<a id="existing-manual-migration--implemented-and-rehearsed"></a>
## Manual migration with per-provider review

The legacy `--enroll-shared` path lets you review each target before deployment.
This procedure requires the same [operating precondition](#migration-operating-precondition).
The individual commands do not display the migration warning.

1. **Preserve the baseline.** Before upgrading, use your 1.x executable's
   `status` to inspect runtime drift. Resolve it through separately approved
   1.x backup or apply. Start from a clean committed checkout and retain the
   old executable and baseline commit ID. Review pending manual ChatGPT backups
   separately. If you already upgraded, establish the baseline before deploying.
2. **Install the current CLI and confirm each local binding.** The installer
   refreshes enrolled bundled skills. When attaching a clone at another path,
   review the path and confirm ordinary provider `init`. Use the same checkout
   for both local harnesses.
3. **Commit the authored split.** Account for every committed instruction
   outside the generated AEC blocks. Review and commit only the shared source,
   current platform policy and provider overlays in use. Preserve existing
   provider files, canonical Codex config and manual ChatGPT backups.
4. **Enroll one provider at a time.** Run the relevant command below. Review
   and commit the selected target and any new platform policy before enrolling
   the next provider. Use `--home ABSOLUTE_PATH` consistently for a custom home.

   ```sh
   aec codex init --repo ABSOLUTE_PATH --enroll-shared
   aec copilot init --repo ABSOLUTE_PATH --enroll-shared
   ```

5. **Approve deployment and verify each enrolled provider.** Require `in_sync`
   for instructions and Codex config. Inspect both Codex runtime files after
   a partial apply and before retrying.

   ```sh
   aec codex apply --repo ABSOLUTE_PATH
   aec codex status --repo ABSOLUTE_PATH
   aec copilot apply --repo ABSOLUTE_PATH
   aec copilot status --repo ABSOLUTE_PATH
   ```

Omit commands for any unused provider. The manual flow prepares and deploys
targets through the individual commands. The interactive flow owns the
automatic completion marker commit.
