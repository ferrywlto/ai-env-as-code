# AI Environment as Code — detailed reference

This is the command and workflow reference. Detailed [migration](migration.md) and
[build and test](development.md) guides are separate.
For the diagram-first overview, see the [project README](../README.md).
Shell commands with relative paths assume the engine repository root unless
their section says otherwise. The command forms below use AEC 3.3. The data
migration target remains `2.0`. See the [migration guide](migration.md#data-format-marker)
for the `.aec-data-format` marker and compatibility with `.aec-version`.

AEC keeps instructions in a Git repository and copies reviewed, committed
versions to your local AI tools. See the [README](../README.md) for the workflow.

## Glossary

```mermaid
flowchart LR
    Runtime[Local harness runtime] -->|capture| Sources[Canonical sources]
    Sources -->|render| Target[Generated platform/harness target]
    Target -->|apply committed content| Runtime
```

These arrows show data directions, not an automatically executed sequence.

| Term | Plain meaning |
|---|---|
| **Capture** | Copy local tool changes into repository source files. This alone does not mean commit or push. |
| **Preflight** | Check whether an operation can proceed safely. |
| **Target** | A generated instruction file for one platform and AI tool. |
| **Preview** | Show proposed changes without writing them. |
| **Fixture** | Disposable test files, separate from your personal environment. |

“Target version” means a data format such as `2.0`. “Runtime” means the files
used by your local AI tool. Safety checks and previews do not apply changes.

## Version history

<details>
<summary>Earlier versions and development milestones</summary>

| Version | Increment |
|---|---|
| 0.1 | Project initialization |
| 0.2 | `init` command |
| 0.3 | `backup` command |
| 0.4 | `init` AEC instruction injection and update |
| 0.5 | `apply` command |
| 0.6 | ChatGPT provider initialization |
| 0.7 | Install the `$aec` Codex skill during ordinary `init` |
| 0.8 | Require explicit repository-aware initialization |
| 0.9 | Commit-first initialization through `backup` and `apply` |
| 0.10 | Attach pulled repositories and explicitly rebind moved paths |
| 0.11.1 | Compare managed Codex `personality` state through `status` |
| 0.11.2 | Apply committed Codex `personality` while preserving runtime config |
| 0.11.3 | Back up runtime Codex `personality` with runtime instructions |
| 0.11.4 | Enroll Codex `personality` in the initial environment baseline |
| 0.12.0 | Report the executable version through the `version` command |
| 0.13.0 | Upgrade recognized official Codex skill guidance explicitly |
| 0.13.1 | Diagnose a running Codex process with a stale executable `PATH` |
| 1.0.0 | First stable release after private end-to-end dogfooding |
| 1.1.0 | Remove AEC runtime instructions and exact official skill files |
| 1.2.0 | Generate a contained uninstaller beside the macOS ARM64 installer |
| 1.2.1 | Apply recommended Roslyn analysis and behavior-preserving cleanup |
| 1.2.2 | Centralize test application execution and Git environment isolation |
| 1.2.3 | Harden backup path containment and Git object verification |
| 1.3.0 | Route managed Codex changes through the bundled `$aec` skill |
| 1.3.1 | Attach completed repositories that include the AEC ChatGPT scaffold |
| 1.4.0-alpha.1 | Initialize native GitHub Copilot CLI instructions and the local AEC skill |
| 1.4.0-alpha.2 | Align Codex, Copilot, and ChatGPT engine source paths by provider |
| 1.4.0-alpha.3 | Smoke-test Copilot initialization through the Windows x64 Native AOT artifact |
| 1.4.0-alpha.4 | Inspect Copilot canonical/runtime instruction drift without mutation |
| 1.4.0-alpha.5 | Capture Copilot runtime instructions into one verified canonical commit |
| 1.4.0-alpha.6 | Apply committed canonical Copilot instructions to the local runtime |
| 1.4.0-alpha.7 | Exercise the complete Copilot lifecycle in an isolated macOS ARM64 workflow |
| 1.4.0-alpha.8 | Add the complete Copilot lifecycle to the isolated Linux ARM64 workflow |
| 2.0.0-alpha.1 | Add internal shared-instruction composition without changing runtime commands |
| 2.0.0-alpha.2 | Add section boundaries and repository-only rendering for enrolled targets |
| 2.0.0-alpha.3 | Enroll one current-platform/provider target from committed authored sources |
| 2.0.0-alpha.4 | Guide safe remote preflight and separately approved publication through the bundled skills |
| 3.0.0-alpha.1 | Provider-first CLI and bundled skill maintenance across enrolled harnesses |
| 3.1.0-alpha.1 | Read-only audit of personal skill file dependencies |
| 3.2 | Apply committed instructions across enrolled providers and build and install with one platform helper |
| 3.3 | Guided setup improvements and the `.aec-data-format` marker for fresh migrations |

</details>

## Git remote transport (skill guidance)

```mermaid
flowchart TD
    Repo[Explicit --repo local path] --> Remote{Tracked remote?}
    Remote -->|No| Local[Warn: local-only AEC]
    Remote -->|Yes| Default{Current branch is remote default?}
    Default -->|No or unknown| Pause[Warn and ask; do not switch]
    Default -->|Yes| Tip[Query remote tip without fetching]
    Tip -->|Same commit| Work[Approved AEC action]
    Tip -->|Different commits| Review[Ask before fetch]
    Tip -->|Unreachable| Pause
    Review --> Fetch[Approved fetch and classification]
    Fetch -->|Strictly behind and clean| Forward[Fast-forward]
    Fetch -->|Ahead, divergent, or dirty| Pause
    Forward --> Work
    Local --> Work[Approved AEC action]
    Work -->|If remote-backed commit created| Push[Separately approved push and verification]
```

Ordinary commands do not fetch, pull, or push. The [interactive migration](#interactive-migration-command)
can fetch and fast-forward within its bounds, but does not push. Bundled skills
run this preflight before a canonical write or runtime apply, not every reply.
For a clone they identify the remote from the current branch's upstream and
query its advertised `HEAD`, without assuming `origin` or `main`. Equal tips
need no fetch; different tips do not establish which is newer. Fetch and a
strictly-behind fast-forward require approval. Ambiguous tracking, an
unreachable remote, pre-existing worktree changes, or a non-default branch
pause the operation. The skill never automatically pulls, merges, rebases,
switches branches, or force-pushes. A new repository without a remote stays
local-only with a warning. Before a separately approved push, show its
destination and ask if it differs from the fetch remote.

For routine source-first instruction edits, publish an approved commit before
the provider's `apply` command so another machine can retrieve the same
canonical version. Ordinary Codex `init` and explicit `migrate` commit and
apply locally before a separately approved external push. The provider's
`status` command compares the local canonical and runtime files.

## Shared-instruction enrollment

For normal enrollment, run [guided init](#guided-init) with
`aec init --repo ABSOLUTE_PATH`.

The three sources are `environment/shared/instructions.md` for rules across
enrolled harnesses, `environment/platforms/<platform>/policy.md` for local paths or OS
rules, and `environment/providers/<provider>/overlay.md` for one harness's
mechanics. AEC does not classify existing instructions automatically. An empty
overlay is valid when reviewed and committed for an enrolled provider.

### Legacy enrollment with `--enroll-shared`

The [manual migration procedure](migration.md#existing-manual-migration--implemented-and-rehearsed)
uses this flag to prepare each provider's target for a separate review and commit.

```mermaid
flowchart LR
    Baseline[Complete provider-specific init] --> Sources[Commit the authored sources]
    Sources --> Enroll["Provider init --enroll-shared"]
    Enroll --> Target[One portable target and an empty policy if needed]
    Target --> Review[Review and commit generated files]
```

After provider-specific initialization, commit the shared instructions, the
provider overlay, and any existing platform policy. Then run the command for
the provider you are migrating.

```text
aec codex init --repo ABSOLUTE_PATH --enroll-shared [--home ABSOLUTE_PATH]
aec copilot init --repo ABSOLUTE_PATH --enroll-shared [--home ABSOLUTE_PATH]
```

The selected provider home and its managed runtime instruction file must exist
outside the data repository and be bound to it. Enrollment validates the
completed AEC repository and committed provider baseline, then creates the
selected target under `environment/targets/<platform>/<provider>/`. If the
current platform has never had a committed policy, enrollment can also prepare
an empty `environment/platforms/<platform>/policy.md`. Review and commit the
generated policy and target before applying. Enrollment performs no runtime,
staging, commit, or push operations. A repeat with the same target reports
`unchanged`. Enrollment preserves existing targets with different content
and reports missing previously committed policies. Shared enrollment supports
Codex and Copilot.
For a pulled checkout at a different path, first confirm ordinary provider
`init` so this machine's runtime binds to `--repo`. Enrollment can then proceed
even if the clean committed legacy provider block still names the original
machine's checkout; it never rewrites that canonical block.

## Migrating an existing 1.x repository to 2.0

For the complete process and safety requirements, see the [migration guide](migration.md).

### Migration operating precondition

See the [migration operating precondition](migration.md#migration-operating-precondition).

### Interactive migration command

See the [interactive migration command](migration.md#interactive-migration-command).

### Existing manual migration — implemented and rehearsed

See the [manual migration procedure](migration.md#existing-manual-migration--implemented-and-rehearsed).

## Sharing migrated instructions between machines

```mermaid
flowchart LR
    A["A: review source edit<br/>render and commit"] -->|"approved Git push"| Remote[(Git remote)]
    Remote -->|"B: exact-byte clone<br/>or fetch + fast-forward"| B["B: local committed target"]
    B --> Confirm["First attachment: confirm local checkout path"]
    Confirm --> Apply["Apply to enrolled providers, then check status"]
    Apply --> Runtime["B runtime: shared target<br/>plus B's local AEC block"]
```

Use the migration sequence above to publish a committed enrolled target from A.
Git may use any host; AEC does not perform the transport. On another machine:

1. Clone the selected data repository to its chosen absolute path, preserving
   committed bytes. Use `git clone --config core.autocrlf=false REMOTE ABSOLUTE_PATH`.
   With GitHub CLI, use
   `gh repo clone OWNER/REPO ABSOLUTE_PATH -- --config core.autocrlf=false`.
   The setting takes effect **before checkout**. A source repository's local
   config does not travel with a clone. AEC rejects newline/filter transformations
   even when `git status` reports clean. Do not enable content-changing checkout
   filters for managed files. For an existing converted checkout, preserve any
   local work and use a fresh clone; changing the setting alone does not restore
   already-converted bytes. Install/select
   the selected local harness home separately; a pulled target does not create
   or activate it.
2. Run `aec init --repo ABSOLUTE_PATH`. It detects the default Codex and Copilot
   homes and uses their committed current-platform targets. If a target is
   missing, it offers enrollment. If the recorded checkout path differs, the
   prompt shows both paths and accepts `yes` to proceed or `no` to decline.
   Attachment updates local runtime files while preserving committed canonical
   files and Git HEAD. A conflicting implicit harness binding still stops
   setup. When enrollment pauses for review,
   review and commit the listed files, then rerun init. When setup completes,
   init applies the attached providers' instructions and the committed personal
   skills. It asks before replacing local skill directories. For custom homes,
   set `CODEX_HOME` or `COPILOT_HOME` before running init.
3. Verify each enrolled provider with `aec codex status --repo ABSOLUTE_PATH`
   or `aec copilot status --repo ABSOLUTE_PATH`. Both machines share committed
   authored text, and each runtime block names its own checkout. Initial apply
   may report `unchanged` because init already used the committed target.
4. For later updates, A reviews the source/target change, commits, and obtains
   push approval. B checks its tracked remote's advertised default-branch tip;
   after approval, explicitly fetches and fast-forwards only a clean, strictly
   behind checkout. Then B separately applies and verifies status. See the remote
   preflight above for ahead, divergent, dirty, or unreachable states.

Before fetching, B's status can still report `in_sync` against its **old local
commit**. It does not prove remote freshness. After fast-forwarding to a changed
target, status reports drift until apply. Neither status nor apply silently
fetches, pushes, merges, or changes the checkout's Git HEAD.

<details>
<summary>Test coverage for sharing between machines</summary>

`GitRoundTripTests` checks Codex and Copilot using two checkout paths and a local
Git remote. It covers publication, retrieval, apply/status, separate local
bindings, and preservation of history and unrelated settings. These are tests
on one host, not verification on two machines or with actual harness applications.

</details>

## Shared-instruction rendering

```text
aec render --repo ABSOLUTE_PATH
```

`render` uses the current supported platform (`macos-arm64`, `windows-x64`, or
`linux-arm64`) and only provider target directories already present under
`environment/targets/<platform>/`. Each enrolled Codex or Copilot target requires
committed Git history and these user-authored sources:

```text
environment/shared/instructions.md
environment/platforms/<platform>/policy.md
environment/providers/<provider>/overlay.md
```

It writes only changed canonical target files under
`environment/targets/<platform>/<provider>/`; it neither initializes a target
directory nor changes a runtime, stages, commits, or pushes. Each output contains
AEC-owned markers around the three authored sections. A target already edited
outside this render flow is preserved and reported as an error. Review and commit
the source and target changes together. Public `status`, `apply`, and `backup`
consume committed enrolled targets; backup attributes supported runtime edits
to the authored sources before rendering affected targets.

## Approved development decisions

- AEC supports local harness configurations. Cloud-hosted use is outside the
  current scope.
- Releases remain alpha/beta until they have been exercised with the actual
  target harness; a version number alone is not a claim of harness validation.
  See [local harness verification](#local-harness-verification).
- The platform/provider roadmap starts with Codex on Windows and Linux, then
  Copilot, Claude, and Gemini on macOS, Windows, and Linux.
- GitHub Actions is manual-only through `workflow_dispatch`. After explicit
  authorization, a run may be started with `gh workflow run`; pushes do not
  start CI automatically.
- `act` can provide local feedback for suitable Linux-container jobs, but it
  does not validate the Windows x64 environment from an ARM Mac.
- CI uses isolated fixtures and never reads or writes the personal AEC data
  repository.

The Windows x64 installer and real Windows Codex harness remain experimental;
the practical details are documented beside the Windows build instructions
below.

## Local harness verification

| Local harness | macOS | Windows x64 | Linux ARM64 |
|---|---|---|---|
| Codex | AEC 3.2 user-verified on two Macs | AEC skill version check | AEC 3.2 user-verified |
| GitHub Copilot CLI | AEC 3.2 user-verified on two Macs | `aec version` check | AEC 3.2 user-verified |
| Claude and Gemini | Not implemented | Not implemented | Not implemented |

Ferry reported verifying AEC 3.2 with both Codex and GitHub Copilot CLI on
two Macs and on Linux ARM64. The earlier macOS managed-instruction check is
recorded in [#4](https://github.com/ferrywlto/ai-env-as-code/issues/4).
On Windows x64, Codex invoked `aec version` through the AEC skill using
Command Prompt, and its shell reported `git version 2.56.1.windows.2`.
GitHub Copilot CLI also ran `aec version`. See the
[hands-on Windows evidence](https://github.com/ferrywlto/ai-env-as-code/issues/39#issuecomment-7567981924).

The AEC 3.2 [Windows x64 smoke run](https://github.com/ferrywlto/ai-env-as-code/actions/runs/47241143710)
and [Linux ARM64 smoke run](https://github.com/ferrywlto/ai-env-as-code/actions/runs/47241132977)
each passed 186 lifecycle tests, the migration rehearsal, the native build
and isolated install, and the installer and uninstaller checks. These runs
used isolated fixtures. See [#35](https://github.com/ferrywlto/ai-env-as-code/issues/35)
for the platform build and installation evidence.

Historical manually dispatched workflows ran focused composition, section,
`render`, and enrollment tests, plus Native AOT smoke flows with isolated
fixtures on [macOS ARM64](https://github.com/ferrywlto/ai-env-as-code/actions/runs/36786570129),
[Linux ARM64](https://github.com/ferrywlto/ai-env-as-code/actions/runs/36786570825),
and [Windows x64](https://github.com/ferrywlto/ai-env-as-code/actions/runs/36789513384).
After a fixture cleanup fix, the Windows rerun passed 41/41 focused tests,
the Native AOT build and isolated smoke checks. Each Native AOT smoke invokes
`aec render` in an isolated fixture. See the [historical verification record](https://github.com/ferrywlto/ai-env-as-code/blob/9b4ad529f07f38639304270f3198ba21579853b0/IMPLEMENTATION_CHECKLIST.md)
for later migration and platform evidence.

## version

```text
aec version
```

`version` reports the installed AEC executable release without reading or changing
a data repository or runtime state. It accepts no options or operands. The former
`aec --version` form is unsupported.

## upgrade

```text
aec upgrade
```

The installation script runs `aec upgrade` with the candidate executable
before replacing the installed binary. Run it separately with the installed
executable to refresh the bundled guidance on demand:

```mermaid
flowchart LR
    Build[Build the new executable] --> Install[Run the platform installer]
    Install --> Upgrade["Candidate runs aec upgrade"]
    Upgrade --> Check{Refresh succeeded?}
    Check -->|Yes| Replace[Install the executable and uninstallation helper]
    Check -->|No| Keep[Keep the existing executable and helper]
```

`upgrade` takes no flags or other arguments. It selects the Codex and Copilot
homes from `CODEX_HOME` and `COPILOT_HOME`, or falls back to `~/.codex` and
`~/.copilot`. Set the appropriate environment variables before running the
installer or `aec upgrade` if you use custom homes.

The command skips absent enrollments and checks both bundles before replacing
any recognized official predecessor. An incomplete, modified, unsupported, or
linked bundle stops the refresh. Replaced files retain their Unix permission
bits. The command reports `upgraded` when it replaces guidance and
`unchanged` when neither bundle needs a refresh. Running it again can finish
an interrupted refresh when the remaining files are still recognized.

The bundled file set is:

| Harness | Files relative to its home |
|---|---|
| Codex | `skills/aec/SKILL.md`, `skills/aec/agents/openai.yaml` |
| Copilot | `skills/aec/SKILL.md` |

This operation leaves the AEC data repository, Git history, runtime instructions,
settings, and unrelated skills intact.

## Skill enrollment and removal

```text
aec codex install [--home ABSOLUTE_PATH]
aec codex uninstall [--home ABSOLUTE_PATH]
aec copilot install [--home ABSOLUTE_PATH]
aec copilot uninstall [--home ABSOLUTE_PATH]
```

Provider `install` adds missing files in an existing harness home. A conflicting
bundle is preserved and reported as an error. Provider `uninstall` removes
only recognized official bundled files and leaves extra files in the skill
directory alone. Both use `--home` when provided, then the provider's home
environment variable, then its default home. They accept no `--repo` and
leave canonical Git data, runtime instructions, and settings intact. Repeating
a completed operation reports `unchanged`.

Use the platform's generated [uninstallation helper](development.md) to
uninstall AEC itself. It verifies the recorded executable and helper paths,
runs both provider skill removal commands, then removes that executable and
helper on success. Other AEC binaries and runtime and Git data are preserved.

## Personal skills

[Guided init](#guided-init) captures personal skills during first-machine
setup and applies the committed collection when machine setup completes. Use
the standalone commands for later skill maintenance.

```text
aec skills backup --repo ABSOLUTE_PATH
aec skills apply --repo ABSOLUTE_PATH
aec skills audit --repo ABSOLUTE_PATH
```

Back up your collection for review and commit. On the destination machine,
apply the committed collection, then audit the installed skills for missing
local file dependencies.

These commands use a Git data repository with a committed HEAD and look for the
following personal skill directories.

| Harness | Personal skill directory |
| --- | --- |
| Codex | `skills/` under `CODEX_HOME`, which defaults to `~/.codex` |
| Copilot CLI | `skills/` under `COPILOT_HOME`, which defaults to `~/.copilot` |

An existing directory participates even if the harness has been uninstalled or
the bundled `aec` skill was never enrolled. AEC reports and skips a missing
directory. If both are missing, backup and apply report `unchanged`.
The bundled `aec` skill uses [provider enrollment](#skill-enrollment-and-removal).

```mermaid
flowchart LR
    Homes[Existing personal skill directories] -->|skills backup| Review[Review environment/skills]
    Review -->|Git commit| Canonical[Committed skill collection]
    Canonical -->|skills apply| Homes
```

**Backup** prepares `environment/skills/<name>/` for review and a separate Git
commit. It merges personal skills into the collection and retains canonical
entries absent from the runtime directories. For a duplicate name, AEC shows
both source paths. Enter `codex` or `copilot` to choose the source. AEC skips that choice when both
copies match the current committed skill's respective renderings. Backup
resolves every choice before writing. End of input cancels the backup. Review
outstanding changes to the canonical skill before backing up a newer copy.

**Apply** renders the committed collection into each existing personal skill
directory. Commit your reviewed changes first so apply can deploy them from
Git. AEC checks all participating directories before writing, lists the skill
directories it would replace in full, and asks once for confirmation. Enter
`yes` to proceed. Other skill directories are
preserved. A repeat apply reports `unchanged`.

If an interrupted operation reports a temporary directory, inspect its
`previous` and `next` copies alongside the named skill before retrying.

Keep `SKILL.md` and portable supporting files in the canonical directory. For a
manual-only skill, `invocation.txt` contains `manual`. AEC renders that setting
into each harness's native metadata. Backup flags native settings it cannot
preserve so you can review them before capture. Supported names use lowercase
letters, digits, and single hyphens, and the name in `SKILL.md` must match the
directory name. Skill files and directories must be regular filesystem entries.
Review any Codex `agents/openai.yaml` containing UI or tool metadata before
backup. The converter supports the simple `allow_implicit_invocation` policy.
Verify skills that refer to harness-specific tools or paths in each target
harness.

**Audit** checks the installed `SKILL.md` for each skill in the committed
collection. It looks for inline links such as `[Conventions](../CONVENTIONS.md)`
and reports relative file targets outside the skill directory. Each harness
report groups identical resolved paths and lists the skills that reference
them. Audit checks file presence without opening dependency files or changing
Git or either harness. It exits with 1 if a dependency, enrolled installation
or harness skills directory is missing. This check looks for simple inline
link syntax, which can also appear in examples. References in prose, link
definitions and paths constructed by scripts are outside this check.

## Apply to enrolled providers

Apply the selected data checkout to both enrolled local harnesses in one
invocation:

```text
aec apply --repo ABSOLUTE_PATH
```

`--repo` takes the absolute path to the data repository root. AEC resolves
homes from `CODEX_HOME` and `COPILOT_HOME`, or the default home directories.
It validates all participating sources, targets, and runtime bindings against
one committed revision before the first write. It then applies Codex
instructions and the managed root `personality`, followed by Copilot instructions.
Update the local data checkout separately before applying a commit published
from another machine. After apply, run status for each enrolled provider:

```text
aec codex status --repo ABSOLUTE_PATH
aec copilot status --repo ABSOLUTE_PATH
```

Check for `in_sync` in each provider's managed-state report.

| Result | Meaning |
|---|---|
| `applied` | AEC updated the provider's runtime. |
| `unchanged` | The runtime already matched the committed target. |
| `skipped (not enrolled)` | The selected home lacks an AEC-managed runtime. Skips alone exit 0. |
| Preflight error | AEC exits 1 before any runtime write. Check the reported target, source, or binding. |
| Apply error | AEC exits 1 and prints the failed provider and any completed results. Earlier writes remain in place. An enrolled provider still waiting to apply reports `not run`. |

Use `aec codex apply` or `aec copilot apply` when deploying one provider, including
when selecting that provider's home with `--home`.

## apply

```text
aec codex apply --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

`apply` has the opposite data-flow direction from `backup`:

```text
committed <repo>/environment/targets/<platform>/codex/AGENTS.md
  + local AEC control block -> existing <codex-home>/AGENTS.md
committed <repo>/environment/providers/codex/config.toml personality
  -> <codex-home>/config.toml personality
```

Use the data repository's root path. Its target, source files and managed config
must be committed and unchanged. The local tool must already be bound to that
repository and platform. Use `aec codex init` to attach or confirm a different checkout.

The managed configuration decision is intentionally non-interactive:

```mermaid
flowchart TD
    Start["Run aec codex apply with an explicit --repo"] --> Validate["Validate committed target, authored sources, config<br/>and bound runtime files"]
    Validate --> Valid{"Are all inputs valid?"}
    Valid -->|"No"| Stop["Stop without changing runtime"]
    Valid -->|"Yes"| Present{"Does runtime have a root personality?"}
    Present -->|"Yes"| Match{"Does it match the committed value?"}
    Match -->|"Yes"| KeepConfig["Leave config.toml unchanged"]
    Match -->|"No"| Replace["Replace only the managed value token<br/>Preserve all other runtime bytes"]
    Present -->|"No"| Warn["Warn on stderr that personality will be added"]
    Warn --> Exists{"Does runtime config.toml exist?"}
    Exists -->|"Yes"| Insert["Insert the committed value at the top<br/>Preserve the original body"]
    Exists -->|"No"| Create["Create config.toml with the committed value"]
    KeepConfig --> Agents{"Does runtime AGENTS.md differ?"}
    Replace --> Agents
    Insert --> Agents
    Create --> Agents
    Agents -->|"Yes"| ApplyAgents["Apply committed target with local AEC block"]
    Agents -->|"No"| KeepAgents["Leave AGENTS.md unchanged"]
    ApplyAgents --> Changed{"Did either runtime file change?"}
    KeepAgents --> Changed
    Changed -->|"Yes"| Applied["Write applied and return 0"]
    Changed -->|"No"| Unchanged["Write unchanged and return 0"]
```

AEC changes only the managed personality value and instructions. Other settings
and comments stay intact. A missing personality is added with a warning, without
another prompt.

If interrupted, one file may have changed while the other has not. Inspect
`status` before running `apply` again. The result is `applied` or `unchanged`;
both mean success. This command does not commit or push.

<details>
<summary>Apply limits and file protection</summary>

The repository must be a non-bare Git working tree with a committed HEAD;
detached HEAD is allowed. Runtime files cannot be inside the data repository.
Existing Unix permissions are retained; a new config is private to the user.
Results over 1 MiB are rejected. Both changes are checked before writing;
each file uses a temporary file and checks before and after replacement.
The two files are not updated as one transaction.

</details>

## backup

```text
aec codex backup --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

`backup` has one explicit runtime-to-repository direction:

```mermaid
flowchart LR
    Runtime[Bound runtime AGENTS.md] -->|one attributable section| Source[Shared, platform, or Codex source]
    Source --> Render[Affected enrolled targets]
    Config[Runtime root personality] --> Canonical[Canonical config.toml]
    Render --> Commit[One exact-path Git commit]
    Canonical --> Commit
```

The selected repository must have a symbolic local branch and a committed,
clean, enrolled target for the current platform and Codex. Runtime instructions
must be bound to that
repository and stamped with the current target digest. Backup accepts zero or
one changed authored instruction section, and an independent managed root
personality change; a config-only change is valid. Control-block edits,
multiple changed sections, missing enrollment, wrong binding, or a stale
target digest stop before writing. Missing runtime `config.toml` or root
`personality` warns and stops. Invalid TOML stops with an error.

Before writing, backup rechecks the runtime inputs and refuses an already
staged index. It replaces only changed canonical sources and regenerates every
affected committed target, including enrolled targets for other platforms.
The managed personality update preserves canonical formatting and does not
copy unrelated runtime TOML. Exact changed paths form one commit with subject
`Backup portable Codex environment`. The command writes `committed <full-sha>`
or `unchanged`; both return exit code 0. Validation and Git failures return 1.
If a later step fails after a file replacement, inspect the uncommitted
repository state before any retry; files are individually guarded, not one
filesystem transaction.

There is no separate backup directory or backup manifest. Git commit history is the
source of truth. `backup` does not push or write runtime state; `apply` remains the
separate repository-to-runtime command.

## Guided init

Run `aec init --repo ABSOLUTE_PATH` for ordinary machine setup. It checks the
homes selected by `CODEX_HOME` and `COPILOT_HOME`, falling back to `~/.codex` and
`~/.copilot`.

### Start from an empty directory

1. Create an empty directory for the data repository and run
   `aec init --repo ABSOLUTE_PATH`. AEC asks separately whether to enroll each
   detected harness. You can choose Codex, Copilot, or both.
2. Review the listed files. AEC prepares a local Git repository with baseline
   copies of existing instructions, shared instructions, a platform policy,
   provider overlays, and targets for the selected harnesses. It also captures
   personal skills from the existing Codex and Copilot CLI skill directories
   into `environment/skills/`. If AEC asks you to resolve a skill name conflict,
   enter `codex` or `copilot` to choose the source. Review the captured skills
   and add instructions to the appropriate shared, platform, or provider source.
3. Rerun `aec init --repo ABSOLUTE_PATH` to regenerate the targets. Review the
   listed instruction and skill files. If a selected harness is already bound
   to another data repository, AEC shows both paths and asks you to confirm
   changing the local binding. Declining preserves the current binding and
   leaves the new setup uncommitted. Enter `yes` at the final review prompt to
   commit and apply the setup. AEC changes the selected local homes and leaves
   the previous data repository intact. If applying the committed skills would
   replace local copies, init lists the directories and asks for confirmation.
4. Configure and publish to a Git remote yourself if you want to share the
   data repository across machines. See the
   [two-checkout workflow](#sharing-migrated-instructions-between-machines).
   For later updates, use `aec apply` for committed instructions and
   `aec skills apply` for committed personal skills.

If live instructions change after AEC captures the baseline, guided setup
stops before committing or overwriting the changed file. Save the edits
separately, restore the original live instructions, and rerun `aec init`.
If setup is still uncommitted and you want to capture the edited instructions,
start in a new empty data directory and copy your reviewed authored sources
into the new drafts. After an interrupted attachment, rerunning `aec init`
reuses the existing setup commit and preserves any already attached instructions.

### Attach an existing repository

AEC attaches installed harnesses with committed current-platform targets, then
asks which remaining harnesses to enroll. When a baseline, authored source, or
target needs review, the command lists the paths and pauses. Review and commit
those files, then rerun init to continue. When setup completes, it automatically
applies the attached harnesses' committed targets and deploys the committed
[personal skills](#personal-skills). If committed skills differ from local
copies, init lists the skill directories it would replace. Enter `yes` to
approve replacement. If you decline, completed instruction setup stays in
place and you can rerun init to apply the skills later. Unrelated local skills
are preserved.

On a first Linux ARM64 checkout of a macOS-only repository, run
`aec init --repo ABSOLUTE_PATH` and accept enrollment for the first harness.
Confirm the checkout path change when prompted. If the Linux platform policy
is missing, AEC creates an empty `environment/platforms/linux-arm64/policy.md`
alongside the first Linux target. Review and commit the listed files, then rerun
init. If both harnesses are installed, accept enrollment for the second harness,
commit its target after review, and rerun init again to apply both committed
targets. Use `aec codex status --repo ABSOLUTE_PATH` and
`aec copilot status --repo ABSOLUTE_PATH` to confirm that both report `in_sync`.

Provider-specific init remains available for targeted setup. When called
directly, it recommends guided init for ordinary machine setup. ChatGPT uses a
separate manual scaffold.

### Switch data repositories after guided init

If both default harnesses are attached to one data repository, running guided
init against a different existing repository can stop with this error:

> Default copilot runtime is bound to a different AEC data repository.
> Recorded repository: … Selected repository: …
> Resolve both default harnesses to one checkout before initializing.

Guided init checks the other default harness's binding before attaching the
first. To switch both, use provider-specific init with an explicit home for
each. The destination checkout must have committed Codex and Copilot targets
for the current platform.

Set `repo` to the absolute path of the destination checkout. This example uses
the standard macOS home directories. If `CODEX_HOME` or `COPILOT_HOME` points to
a different home, use that same absolute path for the corresponding `--home`
so that apply and status select the homes you attached.

```sh
repo="/absolute/path/to/destination-data-repo"
aec codex init --repo "$repo" --home "$HOME/.codex" &&
aec copilot init --repo "$repo" --home "$HOME/.copilot"
```

At each prompt, review the current and destination repository paths and enter
`yes` to switch. The two homes are attached separately. Once both commands
succeed, apply the committed configuration and check the managed state:

```sh
aec apply --repo "$repo"
aec codex status --repo "$repo"
aec copilot status --repo "$repo"
```

Both status reports should show `in_sync` for their managed files. To deploy
the destination repository's personal skills, see [Personal skills](#personal-skills).

## init

```text
aec codex init --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

`init` creates a data repository in a missing or empty directory. It may also resume
only a recognizable baseline-only partial initialization, or attach a clean,
completed AEC repository pulled to the selected path. Other non-empty targets are
rejected. `--repo` is required and must be the absolute path of that source-of-truth
repository. The current working directory and engine repository are never inferred.

`--home` selects the runtime root. When omitted, `init` uses a non-empty
`CODEX_HOME` and then `~/.codex`, matching the other commands. The Codex home must
already exist. Fresh and baseline-only initialization require its regular
`AGENTS.md`; a missing runtime fails before repository or skill mutation. Runtime
`config.toml` may be missing, but any existing file must be valid supported TOML.
If its root `personality` is absent, `init` warns that `none` will be enrolled and
waits until both initialization commits succeed before adding it to runtime. A
completed pulled repository may create either missing runtime file from committed
canonical state, or from its enrolled current-platform target when present.

During ordinary Codex or Copilot init without an explicit home flag, AEC reads
the other harness's implicit home (`CODEX_HOME`/`COPILOT_HOME`, then
`~/.codex`/`~/.copilot`). If its managed runtime block names a different data
repository, init stops before writing.
No other-harness home is created. This 2.0 alpha guard does **not** discover
explicit custom homes; those flags still work, but users must keep both
harnesses on one checkout themselves.

Ordinary `init` also installs these bundled skill metadata files:

```text
<codex-home>/skills/aec/SKILL.md
<codex-home>/skills/aec/agents/openai.yaml
```

Only those two files are managed. Missing files are created, identical files are
retained without rewriting, and unrelated skills or extra files are preserved. A
different existing managed file is treated as a conflict and is never overwritten;
the command fails before creating the repository or changing runtime instructions.
This permits multiple data repositories to share one exact skill installation.

The skill invokes `aec` by command name and stops if it is unavailable on Codex's
`PATH`. The developer-built macOS ARM64 Native AOT workflow is documented below,
but `init` does not search for, build, or run an engine checkout as a fallback. It
still fails closed when either managed skill file differs. After installing a newer
AEC executable, use `aec upgrade` to replace an exact recognized official
predecessor; modified or unknown files are never overwritten.

A resumable target must be a `main` repository containing one recognized root
baseline. Current baselines use `Backup Codex environment` and contain exactly the
runtime `AGENTS.md` bytes plus canonical managed `config.toml`; legacy baselines use
`Backup Codex AGENTS.md` and contain only the runtime instructions. The runtime
managed value must still agree semantically with a current baseline, while both a
missing value and explicit `none` agree with a committed `none`. The working
canonical files may contain only the baseline or exact expected managed result.
Baseline lookalikes, unrelated changes, links, and special entries are rejected.

A completed repository must retain recognizable initialization history. The
two-commit layout uses a recognized backup root and validates the first child's
parent and contents. The older `Initialize AEC data repository` root is recognized
by its managed Codex block and three ChatGPT scaffold paths. Commit subjects after
the root are unrestricted.

Attachment requires symbolic branch `main` and a real `.git` directory whose metadata
remains inside the selected root, along with a clean index and work tree. Both current
canonical files must exactly match committed `HEAD`; instructions must contain a
supported v3 through v6 AEC block and config must contain one supported managed value.
Legacy histories remain attachable after canonical config was added in a later
commit. A truly pre-config completed `HEAD` fails closed instead of inventing state.
Later commits and committed provider files are allowed.

The AEC-managed instruction block is delimited and versioned explicitly:

<details>
<summary>Historical instruction block example (2.0 command spelling)</summary>

```markdown
<!-- AEC:BEGIN version=5 -->
## AI Environment as Code

Use the `$aec` skill for changes to managed personal Codex instructions or configuration.

The AEC data repository selected by `--repo` is `/absolute/path/to/data-repository`.
Treat its Git commit history as the source of truth.
The canonical Codex instructions are `/absolute/path/to/data-repository/environment/providers/codex/AGENTS.md`.
Preserve instructions outside this managed block; do not edit the runtime `AGENTS.md` as the source of truth.

For repository-to-runtime changes, edit and commit the canonical source, run `aec apply`, then verify with `aec status`.
Use `aec backup` only for an explicitly authorized runtime-to-repository capture.
If AEC is unavailable or validation fails, stop without changing managed runtime state.
<!-- AEC:END -->
```

</details>

When no block exists, `init` inserts it at the logical top of the canonical copy,
after an optional UTF-8 byte-order mark, followed by one blank separator line and
the existing instructions. An older version is replaced in place. A current block
is retained byte-for-byte when it already contains the expected managed content and
`--repo` path; otherwise that block is reconciled in place. Duplicate, malformed,
or newer-version markers, invalid UTF-8, NUL bytes, and merged content over 1 MiB
are rejected.

For a fresh target, an explicit `init` invocation authorizes this fixed lifecycle:

```text
runtime AGENTS.md + runtime personality (missing means none)
  -> canonical AGENTS.md + canonical config.toml
  -> commit: Backup Codex environment
  -> reconcile only the canonical AEC instruction block
  -> commit: Initialize AEC instructions
  -> apply both committed managed files to runtime
```

The root commit preserves exact runtime instruction bytes and records only the
managed personality, not machine-owned runtime config. The second commit changes
only instructions and is always created, including as an empty commit when the
baseline already has the exact current block. A recognized legacy baseline resumes
after its existing AGENTS-only root and introduces canonical config in that second
commit without rewriting history. Runtime remains untouched until both commits
succeed. Apply then preserves unrelated runtime TOML while adding or replacing only
`personality`; it stops if either managed runtime value changed since preflight. Git
hooks are isolated, line-ending conversion is disabled locally, exact staged bytes
are verified, and the command does not push. No separate `backup` or `apply`
invocation is needed.

A failure before the second commit leaves the runtime untouched and a recognizable
baseline may resume. A failure after the second commit leaves a complete repository.
Rerunning ordinary `init` at the recorded path uses the attachment flow without
another backup or commit. An unenrolled repository applies its legacy canonical
environment; an enrolled Codex repository uses its committed portable target.

### Pulled-repository initialization

The following flow covers fresh initialization and attachment before the Codex
portable target is enrolled. It never silently changes the recorded path:

```mermaid
flowchart TD
    Start["Select an absolute AEC data repository path"] --> State{"Repository state?"}

    State -->|"Missing or empty"| Preflight["Read runtime AGENTS.md and personality<br/>Warn and choose none when missing"]
    Preflight --> FreshSkill["Install the bundled $aec skill"]
    State -->|"Baseline-only partial"| Resume["Validate instructions and managed config<br/>against the committed baseline"]
    FreshSkill --> Fresh["Create the first AEC repository"]
    Fresh --> Backup["Commit runtime instructions and managed personality<br/>as Backup Codex environment"]
    Resume --> ResumeSkill["Install the bundled $aec skill"]
    ResumeSkill --> Insert
    Backup --> Insert["Insert or update the AEC block"]
    Insert --> InitCommit["Commit initialized instructions"]
    InitCommit --> Apply["Apply committed instructions and personality to runtime"]

    State -->|"Pulled initialized repository without enrolled target"| Read["Validate both committed canonical files<br/>and read the existing AEC block"]
    Read --> Local{"Runtime already bound to --repo<br/>from a different canonical path?"}

    Local -->|"Yes"| Repeat["Leave runtime unchanged<br/>Use status/apply for drift"]
    Repeat --> Ready
    Local -->|"No"| Path{"Local binding or recorded path equals --repo?"}
    Path -->|"Yes"| AttachSkill["Install the bundled $aec skill"]
    AttachSkill --> Apply
    Path -->|"No"| Confirm{"Confirm the displayed path change?"}

    Confirm -->|"No"| Unchanged["Leave repository and runtime unchanged"]
    Confirm -->|"Yes"| RebindSkill["Install the bundled $aec skill"]
    RebindSkill --> Rebind["Bind the local runtime AEC block to --repo<br/>Leave committed canonical bytes and HEAD unchanged"]
    Rebind --> Ready

    State -->|"Other non-empty state"| Reject["Reject without mutation"]

    Apply --> Ready["Local AEC environment is ready"]
    Ready --> Routine["Later: run aec codex apply --repo PATH"]
    Routine --> ApplyPath{"Runtime binding equals --repo?"}
    ApplyPath -->|"Yes"| PortableApply["Apply committed portable target<br/>with this machine's local binding"]
    PortableApply --> Ready
    ApplyPath -->|"No"| Redirect["Stop without changes<br/>Prompt the user to run aec codex init --repo PATH"]
    Redirect -->|"User invokes aec codex init"| Read
```

When a current-platform Codex target is committed, attachment instead uses
this path:

```mermaid
flowchart TD
    Start["Completed repository with enrolled Codex target"] --> Validate["Validate initialization history,<br/>committed target, authored sources, and config"]
    Validate --> Local{"Runtime already has this checkout's portable block?"}
    Local -->|"Yes"| Keep["Leave runtime unchanged; status/apply own drift"]
    Local -->|"No"| Conflict{"Recorded path differs without local binding,<br/>or runtime binds another checkout?"}
    Conflict -->|"Yes"| Confirm{"Confirm the displayed path change?"}
    Conflict -->|"No"| Attach
    Confirm -->|"Yes"| Attach["Compose target plus machine-local AEC block;<br/>update managed personality if needed"]
    Confirm -->|"No"| Unchanged["Leave repository and runtime unchanged"]
    Attach --> Verify["Verify runtime bytes and unchanged Git HEAD"]
```

The enrolled path keeps historical canonical bytes and Git history unchanged.
It upgrades a locally bound legacy block once, but preserves an already-portable
runtime on repeat init. A dirty or stale target, wrong runtime platform, or
conflicting other implicit harness stops before runtime changes.

When the paths differ, ordinary `init` displays both paths and prompts for
`yes` or `no`. Declining or reaching the end of input exits with code 1
before writes. A confirmed Codex attachment preserves every non-AEC byte
and the existing provider-neutral or
ChatGPT-aware block type, then binds only this machine's runtime block to the
selected path. It does not rewrite canonical bytes, create a path-only commit,
or push. Another machine may use a different local path for its clone without
changing the shared Git history.
Once this machine's runtime block is already bound to the selected checkout,
repeating Codex `init` skips confirmation and leaves runtime instructions and config
unchanged. This also preserves a newer portable block installed by `apply`;
use `aec codex status` to inspect drift and `aec codex apply` for deployment. A different
implicit Copilot-home binding still stops init.

Before a routine `apply` writes runtime instructions, it compares the repository
path recorded in the local runtime AEC block with the selected `--repo`. A mismatch returns an
error without changing Git, canonical instructions, installed skills, or runtime,
and prompts the user to run `aec codex init --repo PATH`. Path confirmation
is part of ordinary provider initialization.

### ChatGPT provider initialization

```text
aec chatgpt init --repo ABSOLUTE_PATH
```

Provider initialization extends an existing AEC data repository, so the directory
may be non-empty. It must be the exact root of a real, non-bare Git work tree and
must already contain `environment/providers/codex/AGENTS.md`. A committed `HEAD`
and a clean work tree are not required.

The command creates only missing empty files:

```text
environment/providers/chatgpt/custom-instructions.md
environment/providers/chatgpt/project-baseline.md
environment/providers/chatgpt/gpt-baseline.md
```

Existing manual backups are retained byte-for-byte. The command also upgrades an
earlier managed block—including the released provider-aware version 2 or any
supported version 3 through v5—to the current provider-aware version 6:

### Upgrading an older managed instruction block

`aec upgrade` refreshes enrolled bundled skill files while preserving canonical
and runtime instructions. The ChatGPT initialization command is the explicit
step for upgrading the supported older canonical ChatGPT block:

```mermaid
flowchart LR
    Install[Run the installer, which refreshes bundled guidance] --> Migrate[Run aec chatgpt init --repo PATH]
    Migrate --> Review[Review canonical AGENTS.md]
    Review --> Commit[Commit the canonical change]
    Commit --> Apply[Run aec codex apply --repo PATH]
    Apply --> Verify[Run aec codex status --repo PATH]
```

The migration changes only the canonical AEC block and creates any missing
ChatGPT backup files; it never overwrites an existing manual backup. Review and
commit the canonical `AGENTS.md` before `apply`, so Git history remains the
source of truth. This is the path used to upgrade provider-aware v4 instructions
to v6.

<details>
<summary>Historical instruction block example (2.0 command spelling)</summary>

```markdown
<!-- AEC:BEGIN version=6 -->
## AI Environment as Code

Use the `$aec` skill for changes to managed personal Codex instructions or configuration.

The AEC data repository selected by `--repo` is `/absolute/path/to/data-repository`.
Treat its Git commit history as the source of truth.
The canonical Codex instructions are `/absolute/path/to/data-repository/environment/providers/codex/AGENTS.md`.
Preserve instructions outside this managed block; do not edit the runtime `AGENTS.md` as the source of truth.

For repository-to-runtime changes, edit and commit the canonical source, run `aec apply`, then verify with `aec status`.
Use `aec backup` only for an explicitly authorized runtime-to-repository capture.
If AEC is unavailable or validation fails, stop without changing managed runtime state.

Manual ChatGPT instruction backups live under `/absolute/path/to/data-repository/environment/providers/chatgpt/`.
If you detect uncommitted changes there, say that a manual backup is pending and ask before running AEC validation, exact-path staging, commit, and push.
Never automatically capture from or deploy to ChatGPT, and never claim account-side runtime verification.
<!-- AEC:END -->
```

</details>

Instructions outside that block are preserved. `aec chatgpt init` accepts only
`--repo` and does not access a Codex home or its skill. Ordinary
`aec codex init` does not create ChatGPT paths or add ChatGPT guidance.

If an existing supported block records another repository path, provider mode stops
before creating files or changing canonical instructions and directs the caller to
the ordinary confirmed-init flow.

The first change writes `initialized`; an idempotent rerun writes `unchanged`.
Both return exit code 0. `unchanged` describes only the initialized file state—it
does not mean the files are committed. Provider initialization performs no
staging, commit, push, or ChatGPT account operation.

### GitHub Copilot provider initialization (alpha)

```text
aec copilot init --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

```mermaid
flowchart LR
    Init["Ordinary Copilot init"] --> Target{"Current-platform target committed?"}
    Target -->|"No"| Legacy["Retain legacy canonical flow"]
    Target -->|"Yes"| Validate["Validate target and historical canonical file"]
    Validate --> Bind{"Local portable runtime already bound?"}
    Bind -->|"Yes"| Keep["Leave runtime to status/apply"]
    Bind -->|"No"| Confirm["Confirm different checkout path if required"]
    Confirm --> Attach["Write target plus local AEC block only to runtime"]
```

This alpha path extends an existing AEC repository with the native Copilot
instruction contract:

```text
<repo>/environment/providers/copilot/copilot-instructions.md
<copilot-home>/copilot-instructions.md
<copilot-home>/skills/aec/SKILL.md
```

`--home` takes precedence over an absolute `COPILOT_HOME`; otherwise AEC
uses `~/.copilot`. The selected home must already exist and must be outside the data
repository. AEC captures the existing runtime instruction file when the canonical
file is first absent, prepends its Copilot-specific managed block while preserving
all non-AEC bytes, and installs only the bundled `SKILL.md`. When a recognized
canonical file exists without an enrolled target, a repeat `init` applies it
back to the selected runtime path. A path mismatch displays both paths and
asks for `yes` or `no` before rebinding. For a clean, committed canonical file
in a pulled checkout, confirmed init changes only this machine's runtime AEC
block. Canonical bytes and Git `HEAD` remain unchanged. A subsequent run skips
confirmation for the same binding.
Once the current-platform Copilot target is committed, ordinary `init` validates
it against committed shared, platform, and Copilot-authored sources, then uses it
instead of legacy canonical instruction bytes for runtime attachment. The local
AEC block names this machine's checkout; the historical canonical file and Git
`HEAD` remain unchanged. A locally bound portable runtime is left alone on
repeat init, so use `aec copilot status` and `aec copilot apply` for later drift. Dirty or stale
targets and wrong-platform runtime blocks stop before replacement.
A customized `skills/aec/SKILL.md` stops before instruction files are changed.
With an implicit home, a conflicting Codex checkout stops setup.

The command does not manage `config.json`, which is Copilot application state rather
than the user-authored instruction contract. It does not stage, commit, push, or
invoke Copilot. Review and commit the canonical instruction file after initialization
so Git history becomes its source of truth. Portable `backup` requires a later
completed enrollment and stamped runtime baseline; it does not initialize one.

Read-only Copilot status uses the same selected repository and home:

```text
aec copilot status --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

It validates the current-platform enrolled target against its committed shared,
platform, and Copilot-authored sources, then compares the target plus local AEC
block with runtime `copilot-instructions.md`. A legacy runtime block reports
`different`; a missing runtime file reports `missing`. A missing or dirty
target, wrong repository/platform binding, or missing provider home is an
error—there is no fallback to the legacy canonical file. It returns 0 for
`in_sync`, 2 for drift or missing runtime instructions, and 1 for validation
failure without partial output. The command does not write files, stage,
commit, push, or invoke Copilot.

Copilot backup is the explicit runtime-to-repository direction:

```text
aec copilot backup --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

It requires a committed current-platform enrolled target and a stamped runtime
block bound to this repository and target digest. It attributes exactly one
changed shared, platform, or Copilot section; control-block edits, a stale
target, or changes to multiple sections stop before writing. The writer
rechecks runtime and Git state, refuses a detached HEAD or existing staged
changes, then commits only the authored source and every affected enrolled
target as `Backup portable instructions`. No attributable drift reports
`unchanged`. It never changes runtime instructions or pushes. A failed
multi-file write may leave partial uncommitted repository changes; inspect
them before retrying.

Copilot apply is the explicit committed repository-to-runtime direction:

```text
aec copilot apply --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

It requires a clean, enrolled rendered target for the current platform that
matches the committed authored sources, plus an existing runtime file bound to
the selected repository and, when recorded, current platform. A missing
runtime file directs the user to provider `init`; there is no fallback to the
legacy canonical file. Apply revalidates the committed target and runtime
bytes, atomically replaces only runtime `copilot-instructions.md` when needed,
then checks the result. Equal
bytes report `unchanged` without a rewrite.
It never captures runtime changes, changes canonical data, stages, commits, pushes,
manages `config.json`, or installs/upgrades the skill.

Exact official predecessor Copilot skills are upgraded during ordinary provider
`init`; customized skills still fail closed. See [upgrade](#upgrade) and
[skill enrollment and removal](#skill-enrollment-and-removal) for operations
that touch only bundled skill files. See
[local harness verification](#local-harness-verification) for the Copilot
instruction check.

## status

The `status` command is read-only:

```text
aec codex status --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

`--repo` identifies the committed current-platform target and its authored
inputs, plus the managed Codex config source:

```text
<repo>/environment/shared/instructions.md
<repo>/environment/platforms/<current-platform>/policy.md
<repo>/environment/providers/codex/overlay.md
<repo>/environment/targets/<current-platform>/codex/AGENTS.md
<repo>/environment/providers/codex/config.toml
```

`--home` identifies the observed runtime root. When omitted, the tool uses a
non-empty `CODEX_HOME` environment variable and then falls back to `~/.codex`. It
observes `<codex-home>/AGENTS.md` and `<codex-home>/config.toml`. Explicit paths and
`CODEX_HOME` must be absolute; neither the executable nor current working directory
is treated as the data repository. Repository and runtime paths must not contain
symbolic-link or reparse-point ancestors, and the runtime must remain outside the
data repository.

The command verifies the clean committed target matches the committed authored
sources, then compares it plus the local AEC block with runtime `AGENTS.md`.
There is no fallback to the legacy canonical `AGENTS.md`. For `config.toml`, it compares only
the root `personality` value and ignores formatting, comments, unrelated root
settings, and table-scoped settings. The canonical config may contain only that
managed setting. Supported values are `none`, `friendly`, and `pragmatic`. Managed
declarations may use bare or quoted root keys and single-line basic or literal TOML
strings; multiline managed strings fail closed.

After validating both artifacts without changing any file, `status` writes:

```text
codex/AGENTS.md   in_sync
codex/config.toml in_sync
```

Each line uses one of these states:

| Status | Meaning | Exit code |
|---|---|---:|
| `in_sync` | Canonical and runtime content agree | 0 when both agree |
| `different` | Managed canonical and runtime content differ | 2 |
| `missing` | The runtime file or managed runtime value is absent | 2 |

Invalid arguments, missing roots or committed target/config data, dirty authored
sources or target, wrong repository/platform binding, symbolic links, directories,
files over 1 MiB, invalid UTF-8, duplicate or ambiguous managed declarations,
unsupported personality values, and file-system failures write a diagnostic to
standard error and return exit code 1 without partial status output.

## Codex configuration ownership

AEC manages selected personal Codex settings rather than copying the whole runtime
`config.toml`. The canonical source is:

```text
<repo>/environment/providers/codex/config.toml
```

The canonical file contains only AEC-managed root settings. Runtime content outside
those settings remains machine-owned and must be preserved. The first managed key
is `personality`:

```toml
personality = "none"
```

`none` is the default when the runtime key is missing. The
[OpenAI Codex configuration reference](https://learn.chatgpt.com/docs/config-file/config-reference)
documents `none`, `friendly`, and `pragmatic` as supported personality values; AEC
accepts all three. `model` and `model_reasoning_effort` remain outside AEC ownership
unless a later explicit design decision enrolls them.

The intended data flow remains directional:

```text
status: compare canonical and runtime managed values without mutation
backup: existing runtime managed values -> canonical values -> Git commit
apply:  committed canonical values -> runtime managed values
```

`apply` warns before inserting a missing runtime key and otherwise replaces only the
managed value. `backup` remains strictly runtime-to-repository: when the key is
absent, it warns and stops without changing either side. `init` captures an existing
supported runtime value in the root environment commit. When it is absent, `init`
warns, records `none` in that commit, and adds `personality = "none"` to runtime only
after both initialization commits succeed.

### Why `MEMORY.md` is not managed

AEC does not copy Codex memory into Git. Memory is generated working context,
may contain sensitive history, and can become stale. Put lasting rules in your
managed instructions or project documentation instead.

## Build, test, and run

Install Git, the .NET 10 SDK, and the
[build prerequisites for your platform](development.md#build-prerequisites).
AEC launches the Git CLI as a subprocess. On Windows, install Git for Windows
and make `git.exe` available on the PATH inherited by Codex. GitHub Desktop
is optional. Run `git --version` in Codex to verify access.
Use GitHub CLI (`gh`) for the [Windows clone command](development.md#clone-on-windows)
or for optional GitHub operations such as managing Actions runs.
From the engine checkout, run the helper for your platform, then run
`aec version` to check the installed executable.

| Platform | Build and install |
|---|---|
| Apple-silicon macOS | `./scripts/build-and-install-osx-arm64.sh` |
| Ubuntu Linux ARM64 | `./scripts/build-and-install-linux-arm64.sh` |
| Windows x64 (PowerShell 7) | `.\scripts\build-and-install-win-x64.ps1` |

Each helper builds the Native AOT executable before running its platform
installer. See the [build and test guide](development.md) for prerequisites,
installation paths, and troubleshooting. On Windows, follow the
[Windows installation verification steps](development.md#verify-the-windows-installation)
to set your user PATH and verify the AEC skill in a fresh Codex session.

### Test strategy and expected duration

See the [test strategy](development.md#test-strategy-and-expected-duration).

### Experimental Native AOT build on Windows x64

See the [Windows build guide](development.md#experimental-native-aot-build-on-windows-x64).

### Experimental Native AOT build on Ubuntu Linux ARM64

See the [Linux build guide](development.md#experimental-native-aot-build-on-ubuntu-linux-arm64).

### Native AOT on Apple-silicon macOS

See the [macOS build guide](development.md#native-aot-on-apple-silicon-macos).

### Codex cannot find a newly installed `aec`

See [installation troubleshooting](development.md#codex-cannot-find-a-newly-installed-aec).

## Current boundaries

The tool does not implement `diff`, `verify`, `restore`, manifests, automatic
ChatGPT capture/deployment, prebuilt binary distribution, or pushing. `render`
changes repository targets only. Top-level `aec apply` deploys committed
targets for enrolled providers on the current platform. Provider-specific
`apply` deploys only the selected provider's target.

Source writes and Git commits operate only on the data repository explicitly
selected with `--repo`; they never infer or modify the engine repository.

## License

This project is available under the [GNU Affero General Public License v3.0](../LICENSE).

## Landing page

The dependency-free GitHub Pages landing page is in [index.html](index.html).
It is ready to publish from the `docs/` directory when GitHub Pages is explicitly
enabled for the repository.

If you find it useful, please consider citing the original work by
[@ferrywlto](https://github.com/ferrywlto) or
[buying me a coffee](https://www.paypal.com/paypalme/ferrywlto). ☕️
