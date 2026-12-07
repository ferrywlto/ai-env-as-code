---
name: aec
description: Use for AEC-managed local GitHub Copilot CLI instructions, including init, status, backup, apply, enrollment, and render.
---

# AEC for GitHub Copilot

Require an explicitly selected absolute AEC data-repository path for `--repo`;
never infer it from the engine checkout, current directory, executable, or
skill. Use for local Copilot CLI instruction and bundled skill work through AEC.
Versioned AEC instruction blocks may contain historical 2.0 command names.
Use the v3 commands in this skill when a block shows older syntax.

## Git remote preflight

For ordinary commands, before an AEC canonical write (`init`, `backup`,
`render`, or a manual edit)
or runtime `apply`, inspect Git state and use each participating provider's
`status` to identify local drift and confirm direction. Skip status for a
new repository without a baseline. Do not run preflight on unrelated replies.
Provider status never checks the remote.

For a remote-backed repository, identify the remote from the current branch's
upstream and query its advertised default-branch `HEAD`; assume neither
`origin` nor `main`. Pause if tracking/default-branch identity is ambiguous,
either local or upstream branch is not that default, or pre-existing worktree
changes could mix with this operation. Never switch branches or silently
absorb/discard changes.

Compare local `HEAD` with the advertised tip without fetching. Equal means no
fetch; different does not establish which is newer. If different, seek
approval to fetch and, only when clean and strictly behind, fast-forward from
that upstream. Stop on ahead/diverged/ambiguous state. An unreachable remote
means freshness is unknown: stop. With no remote, permit approved local work
but warn it is not shared. Ordinary commands never automatically pull, merge,
rebase, or force-push.

After a canonical commit, obtain separate push approval. Resolve and show the
push destination; ask if it differs from the fetch remote or is ambiguous.
Push only the current branch to an explicit destination and verify publication
before routine remote-backed `apply`; stop if push fails. `backup`, `render`,
and `init` do not themselves authorize pushing.

## Migrate a 1.x data repository

Only with explicit authorization for repository commits, bounded retrieval,
and runtime apply, run from a separate terminal after closing affected harness
sessions and pausing other writers:

```text
aec migrate 2.0 --repo ABSOLUTE_PATH
```

Migration discovers enrolled local Codex and Copilot homes through
`CODEX_HOME` and `COPILOT_HOME`, then their default home paths. Both selected
providers may be affected. It requires a tracked default-branch remote and
may fetch and fast-forward; it never pushes. Inspect the selection and preserve
personal data before authorization. Do not run migration inside a harness
being migrated. Use a plain editor to review and fill the prepared sources;
do not infer their classification. Enter exactly `DONE` only when the user has
reviewed them. EOF or cancellation stops before completion. Inspect retained
commits, files, staging and runtime before starting a fresh invocation. A fresh
invocation starts at preflight and may require a new Preserve/Overwrite choice.

## Shared instructions

Propose the source of each rule for review: shared across enrolled harnesses,
platform-specific paths/OS policy, or Copilot-only overlay. Never infer a
split from existing `copilot-instructions.md`.

After reviewing and committing the shared instructions, Copilot overlay, and any
existing platform policy, enroll Copilot on the current platform with authorization:

```text
aec copilot init --repo ABSOLUTE_PATH --enroll-shared [--home ABSOLUTE_PATH]
```

Enrollment prepares the portable target and can create an empty policy on a
platform with no committed policy history. It performs no runtime write,
staging, commit, or push. Review the generated files before a separate commit.
For later approved source changes,
show affected targets, run `aec render --repo ABSOLUTE_PATH`, then review and
separately approve the source/target commit. `render` does not touch runtime
or Git history. Ordinary `status`/`backup`/`apply` require the enrolled,
committed target; stop if enrollment is absent.

For normal machine setup, use `aec init --repo ABSOLUTE_PATH`. First-machine
setup captures personal skills for review alongside instructions. When setup
completes, guided init applies committed targets and skills to the attached harnesses.
Obtain the user's deployment approval before running or resuming guided init.
Ask the user which skill copy to keep when names conflict. Obtain approval
before confirming enrollment, a path change, or replacement of local skills.
If setup pauses, review the listed files and obtain approval for any setup
commit before continuing.

For targeted Copilot setup:

```text
aec copilot init --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

Copilot home resolves from `--home`, absolute `COPILOT_HOME`, then
`~/.copilot`. Init reconciles only native/canonical
`copilot-instructions.md` and this skill, not `config.json`.
With an implicit home, init stops if implicit Codex is bound to another data
checkout. An explicit custom-home flag is outside this cross-harness check;
keep both harnesses on one checkout yourself.
For a pulled checkout whose committed Copilot source records another machine's
path, obtain explicit user confirmation before supplying `yes` to init.
Confirmed init changes the local runtime binding and keeps Git history intact. A
conflicting implicit Codex checkout still stops.

Read-only comparison with the committed current-platform target and local AEC
block:

```text
aec copilot status --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

`in_sync` exits 0; `different`/`missing` exit 2; validation failure exits 1.
Status never changes runtime or canonical files.

Only with approval for runtime-to-repository capture and commit:

```text
aec copilot backup --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

Backup requires a stamped runtime block bound to the selected repository and
current target digest. It attributes one changed shared, platform, or Copilot
section, then commits only that authored source and all affected enrolled
targets. A stale digest, edited control block, or multi-section drift stops.
No attributable drift reports `unchanged`. It never writes runtime or pushes;
inspect the repository before retrying after a partial write failure.

With approval to deploy to all enrolled local providers, run
`aec apply --repo ABSOLUTE_PATH`. It uses `CODEX_HOME` and `COPILOT_HOME` or
their defaults. Review the per-provider results and verify each participating
provider with `aec copilot status --repo ABSOLUTE_PATH` or
`aec codex status --repo ABSOLUTE_PATH`. If a provider fails after an earlier
one completed, inspect the reported runtimes before retrying.

With approval to deploy to Copilot alone:

```text
aec copilot apply --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

Apply requires the clean, committed current-platform target and matching
repository/platform runtime binding, then replaces only runtime
`copilot-instructions.md`; matching runtime reports `unchanged`. It never
captures runtime, commits, pushes,
manages `config.json`, or installs/upgrades the skill.

## Bundled AEC skill maintenance

The install script runs `aec upgrade` when installing a new executable. Run
`aec upgrade` separately only with explicit authorization. It accepts no flags,
checks both selected homes (`COPILOT_HOME` and `CODEX_HOME`, or their defaults),
and refreshes recognized official bundles. It skips absent enrollments and does
not change the executable, runtime instructions, settings, or Git data.

With explicit authorization, enroll or remove only the bundled AEC skill:

```text
aec copilot install [--home ABSOLUTE_PATH]
aec copilot uninstall [--home ABSOLUTE_PATH]
```

These commands take no `--repo`. Install adds a missing bundle and refuses to
overwrite existing guidance. Uninstall removes only recognized official files.
Use the platform's generated uninstallation script with explicit authorization
to remove both skill enrollments and the executable. Runtime instructions,
settings, unrelated skills, and Git data stay intact. For a custom Copilot home,
set `COPILOT_HOME` when running the script.
