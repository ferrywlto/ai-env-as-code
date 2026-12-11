<a id="ai-environment-as-code--detailed-reference"></a>

# AEC command reference

These commands use **AEC 3.4**. The shared-instruction data format remains
`2.0`. See the [README](../README.md) for setup, the [migration guide](migration.md)
for 1.x repositories, and the [build guide](development.md) for installation.

Supply the absolute data repository root for every `--repo`. Provider-specific
commands accept `--home` where shown. An explicit home takes precedence over
`CODEX_HOME` or `COPILOT_HOME`, then `~/.codex` or `~/.copilot`.
Use absolute paths and keep runtime homes outside the data repository.
Managed paths must be regular files and directories without symbolic-link
or reparse-point ancestors.

## Glossary

| Term | Meaning |
|---|---|
| **Runtime** | The local files the harness reads. |
| **Authored sources** | Shared, platform, and provider files you edit in the data repository. |
| **Target** | The generated instruction file for one platform and harness. |
| **Capture** | Copy runtime changes into repository sources. Each command specifies whether it commits. |
| **Preflight** | Validate inputs and check whether an operation can proceed. |
| **Preview** | Show proposed changes before writing. |
| **Fixture** | Disposable files for testing. |

## Guided init

```text
aec init --repo ABSOLUTE_PATH
```

Use guided init for ordinary setup. It discovers the selected local Codex and
Copilot homes, offers enrollment, and applies the committed instructions and
personal skills for attached providers when setup completes.

### Start from an empty directory

1. Run guided init and choose which detected harnesses to enroll. AEC prepares
   baseline copies, authored sources, and generated targets. It also captures
   personal skills. If a skill name conflicts, enter `codex` or `copilot` to select
   the source.
2. Review the listed files and edit the shared, platform, and provider sources.
   Rerun init to regenerate the targets. Review the results and enter `yes`
   at final review to commit and apply. For a harness already bound elsewhere,
   confirm the displayed path change before the setup commit. Declining leaves
   the existing binding in place and the new setup uncommitted.
3. Review the list of skill directories before approving replacement. To share
   the result, [publish the data repository separately](#sharing-migrated-instructions-between-machines).

Changes to live instructions after baseline capture stop setup. To finish with
the original baseline, save the new edits separately, restore the original live
instructions, and rerun init. To capture the newly edited instructions before
setup has committed, start in a fresh directory and copy over your reviewed
authored drafts. A retry after interrupted attachment reuses the setup commit.

### Attach an existing repository

Run guided init against the selected checkout. It attaches installed harnesses with
committed current-platform targets and offers enrollment for those without one.
For each enrollment pause, review and commit the listed files before rerunning
init. On a new platform such as Linux ARM64, the first enrollment can prepare
an empty platform policy alongside the first target. A second provider can
require a separate review and commit.

Confirm a changed checkout path when prompted. At the end, check that each
attached provider reports `in_sync` with [status](#status). If you decline a
personal skill replacement, instruction setup stays in place. Rerun init to
deploy the committed skills later.

### Switch data repositories after guided init

When both default harnesses are bound to another repository, guided init can
stop on the conflicting binding. Use provider-specific init with explicit homes
to switch them individually. The destination must have committed
current-platform targets for both providers.

```sh
repo="/absolute/path/to/destination-data-repo"
aec codex init --repo "$repo" --home "$HOME/.codex" &&
aec copilot init --repo "$repo" --home "$HOME/.copilot"
```

Substitute the actual homes if they differ from the defaults. Review and
confirm each displayed path pair. Set `CODEX_HOME` and `COPILOT_HOME` for any
custom homes before [bulk apply](#apply-to-enrolled-providers), or pass the same
explicit homes to provider [apply](#apply) and [status](#status). Deploy the
destination's [personal skills](#personal-skills) separately.

## init

```text
aec codex init --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
aec copilot init --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

Use provider-specific init for a targeted setup or confirmed path change.
Without `--home`, a different checkout binding in the other implicit harness
stops setup. An explicit home gives you control over that provider's binding.

- **Codex.** A new or recognizable baseline-only repository needs an existing
  home and runtime `AGENTS.md`. Init captures instructions and the managed
  `personality`, commits the baseline and initialized repository, then updates
  runtime. The baseline records `none` if the runtime key is missing. A pulled
  repository must have recognizable initialization history, a clean `main`
  checkout, and canonical files matching committed `HEAD`.
- **Copilot.** Init extends an existing AEC repository and uses the selected home's
  `copilot-instructions.md`. When the canonical file is absent, it captures the
  existing runtime instructions and adds an AEC block. Review and commit that
  file separately. Copilot init never stages or commits its canonical changes.
  Copilot `config.json` stays outside AEC ownership.

### Pulled-repository initialization

Provider init validates committed inputs. An available current-platform target
takes precedence over historical canonical instructions. A conflicting bundled
skill, dirty target, or wrong-platform binding stops replacement. Init displays
both paths for a rebind and applies it only after `yes`. Rebinding updates the
local runtime without rewriting shared canonical bytes or Git history.
A repeat against an already bound portable runtime leaves drift for
[status](#status) and [apply](#apply). Neither provider pushes.

<a id="github-copilot-provider-initialization-alpha"></a>

### ChatGPT provider initialization

```text
aec chatgpt init --repo ABSOLUTE_PATH
```

Select an existing non-bare data repository containing
`environment/providers/codex/AGENTS.md`. It creates missing empty files under
`environment/providers/chatgpt/`: `custom-instructions.md`,
`project-baseline.md`, and `gpt-baseline.md`. Existing manual backups are
preserved. A supported older canonical ChatGPT-aware block may be upgraded
while preserving instructions outside the block. If its recorded checkout path
differs, resolve that through confirmed Codex init first. This command accepts
only `--repo`, leaves staging and commits to you, and does not access ChatGPT or
the local Codex home.

### Upgrading an older managed instruction block

For a supported older ChatGPT-aware canonical block, run
`aec chatgpt init --repo ABSOLUTE_PATH`, review and commit the canonical change,
then use the appropriate Codex [apply](#apply) and [status](#status) workflow for
your repository. [Upgrade](#upgrade) refreshes bundled skills only.

## Shared-instruction enrollment

| Authored source under `environment/` | Contents |
|---|---|
| `shared/instructions.md` | Rules shared by enrolled harnesses. |
| `platforms/<platform>/policy.md` | OS rules and machine-specific paths. |
| `providers/<provider>/overlay.md` | Harness-specific mechanics. |

Use [guided init](#guided-init) for ordinary enrollment. You decide how to
classify your existing instructions. An empty reviewed overlay or policy can
be committed.

### Legacy enrollment with `--enroll-shared`

The [manual migration flow](migration.md#existing-manual-migration--implemented-and-rehearsed)
uses provider init to prepare one reviewed target at a time.

```text
aec codex init --repo ABSOLUTE_PATH --enroll-shared [--home ABSOLUTE_PATH]
aec copilot init --repo ABSOLUTE_PATH --enroll-shared [--home ABSOLUTE_PATH]
```

Finish provider-specific init and commit the authored sources before enrollment.
The provider home and managed runtime must exist and be bound to the checkout.
Enrollment prepares one target and can create an empty policy when the
platform has no committed policy history. It preserves a differing target and
reports a missing previously committed policy. Review and commit the files before applying.
The command leaves runtime, staging, and Git history alone.

## Shared-instruction rendering

```text
aec render --repo ABSOLUTE_PATH
```

Render regenerates existing provider targets under
`environment/targets/<platform>/<provider>/` from the shared, platform, and
provider sources. Supported platforms are `macos-arm64`, `linux-arm64`, and
`windows-x64`. The repository needs committed history. Render preserves a target
edited outside this flow and reports an error. Review and commit source and
target changes together. Rendering does not enroll a missing target or write
to a runtime.

## Apply to enrolled providers

```text
aec apply --repo ABSOLUTE_PATH
```

Bulk apply preflights all participating providers against one committed revision
before writing. It applies Codex first, including managed `personality`, then
Copilot. Unenrolled homes are skipped. `applied`, `unchanged`, and skips alone
exit 0. A preflight failure exits 1 before writes. A later failure exits 1 and
reports completed writes and any provider still waiting. Check [status](#status)
before retrying.

## apply

```text
aec codex apply --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
aec copilot apply --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

Use provider apply to select one harness or an explicit home. It requires a
clean committed current-platform target matching its authored sources and an
existing runtime bound to that repository. Reattach a missing or differently
bound runtime with the provider's `init`. Apply leaves legacy canonical content
and Git history alone. Codex updates its instructions and managed
[configuration](#codex-configuration-ownership); Copilot updates
`copilot-instructions.md`. Each file write is guarded independently. If a Codex
configuration or instructions write is interrupted, inspect both with status.

## backup

```text
aec codex backup --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
aec copilot backup --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

Backup captures runtime-to-repository changes. Use a symbolic local branch
with an empty staged index, a clean committed enrolled target, and runtime
instructions stamped with its digest and bound to that checkout. AEC attributes
at most one edited shared, platform, or provider section. A managed Codex
`personality` change can also be captured, including on its own. Control-block
edits, multiple changed sections, stale targets, or a missing runtime
`personality` stop backup.

AEC rechecks runtime and Git state, updates the relevant source, regenerates
affected enrolled targets across platforms, and commits only the changed paths.
It reports `committed <full-sha>` or `unchanged`. Inspect any partial
uncommitted changes after failure before retrying. Backup leaves runtime files
alone. Push separately after reviewing the commit.

## status

```text
aec codex status --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
aec copilot status --repo ABSOLUTE_PATH [--home ABSOLUTE_PATH]
```

Status verifies the committed current-platform target against its authored
sources and compares managed runtime state. Codex reports `AGENTS.md` and root
`personality`; Copilot reports `copilot-instructions.md`. It is read-only and
checks the local checkout.

| Exit | Result |
|---|---|
| 0 | All managed files or values are `in_sync`. |
| 2 | At least one managed runtime file or value is `different` or `missing`. |
| 1 | Validation failed, for example due to a dirty target or wrong runtime binding. |

## Codex configuration ownership

AEC manages the root `personality` in
`environment/providers/codex/config.toml`. That source contains only the managed
key, with one of `none`, `friendly`, or `pragmatic`. Use a single-line TOML
string. AEC preserves runtime comments, formatting, other settings, and table
values. Apply warns before inserting a missing root key. Backup stops if the
runtime file or managed key is missing.

### Why `MEMORY.md` is not managed

Put lasting rules in authored instructions or project documentation. Codex
memory is working context and can contain sensitive or stale history.

## Personal skills

```text
aec skills backup --repo ABSOLUTE_PATH
aec skills apply --repo ABSOLUTE_PATH
aec skills audit --repo ABSOLUTE_PATH
```

These commands use a data repository with committed `HEAD` and the existing
`skills/` directories in the selected harness homes. Missing skill directories
are skipped by backup and apply. The bundled AEC skill has separate
[enrollment commands](#skill-enrollment-and-removal).

| Command | Behavior |
|---|---|
| `backup` | Merge runtime skills into `environment/skills/<name>/` for review and a separate commit. Canonical entries absent from runtime are retained. For a conflicting name, select `codex` or `copilot`; end of input cancels. |
| `apply` | Render the committed collection into the existing homes. AEC checks all selected homes before writing and lists full skill directories to be replaced. Enter `yes` to proceed. Unrelated skills are preserved. |
| `audit` | Check installed `SKILL.md` files for simple relative links that resolve outside each skill directory. It exits 1 if a dependency, enrolled installation, or harness skills directory is missing. It checks presence without opening dependency files. |

Keep `SKILL.md` and supporting files in the canonical skill directory. The
declared skill name must match its directory name, using lowercase letters,
digits, and single hyphens. `invocation.txt` with `manual` renders a manual-only
policy. Review native UI or tool metadata before capture, and verify
harness-specific paths or tools in their target harness. After an interrupted
operation with a reported temporary directory, inspect its `previous` and
`next` copies before retrying.

## Skill enrollment and removal

```text
aec codex install [--home ABSOLUTE_PATH]
aec copilot install [--home ABSOLUTE_PATH]
aec codex uninstall [--home ABSOLUTE_PATH]
aec copilot uninstall [--home ABSOLUTE_PATH]
```

Install adds missing bundled files and preserves conflicting copies. Uninstall
removes recognized official files while preserving extra skill files. These
commands use an existing harness home and accept no `--repo`. To remove the
executable as well, use the [installer-generated helper](development.md).

## upgrade

```text
aec upgrade
```

Refresh recognized official bundled skills in the selected Codex and Copilot
homes. The command checks both bundles before replacement and skips absent
enrollments. Modified, incomplete, unsupported, or linked bundles stop the
refresh. A retry can finish an interrupted refresh if remaining files are still
recognized. Platform installers run this with the candidate executable before
replacing the installed binary. Personal skills, runtime instructions,
configuration, and Git data are preserved.

## version

```text
aec version
```

Prints the executable version without reading the data repository or runtime.
AEC 3.4 prints `3.4.0`. Use the subcommand with no arguments.

## Migrating an existing 1.x repository to 2.0

### Migration operating precondition

See [how to prepare harnesses and protect your data](migration.md#migration-operating-precondition).

### Interactive migration command

See [interactive migration](migration.md#interactive-migration-command) for
`aec migrate 2.0 --repo ABSOLUTE_PATH`, review and retry steps, and
[marker compatibility](migration.md#data-format-marker).

### Existing manual migration — implemented and rehearsed

See [manual migration](migration.md#existing-manual-migration--implemented-and-rehearsed).

## Sharing migrated instructions between machines

1. Review, commit, and publish the authored sources and targets from the source
   machine. On the destination, clone with line-ending conversion disabled
   before checkout.

   ```sh
   git clone --config core.autocrlf=false REMOTE ABSOLUTE_PATH
   gh repo clone OWNER/REPO ABSOLUTE_PATH -- --config core.autocrlf=false
   ```

   Use one command. Avoid content-changing checkout filters for managed files.
   If an existing clone has converted bytes, preserve local work and clone
   afresh. Changing the setting does not restore already-converted files.
2. Install the local harnesses separately and [attach the existing
   repository](#attach-an-existing-repository) with guided init. Each runtime
   records its own local checkout path.
3. For later updates, use the [Git preflight](#git-remote-transport-skill-guidance)
   before retrieval. Apply from the local committed targets and verify with
   [status](#status). `in_sync` before retrieval can refer to an older commit.

## Git remote transport (skill guidance)

Ordinary AEC commands operate on the local checkout. The bundled skills identify
the upstream remote and query its advertised default-branch tip before a
remote-backed canonical write or runtime apply. With matching tips, no fetch
is needed. With different tips, ask before fetching and fast-forward only a
clean, strictly behind checkout on the default branch. Ambiguous tracking,
dirty or divergent histories, and unreachable remotes pause the operation.

Show the push destination and obtain separate approval before publication.
Routine source-first edits should be published before remote-backed runtime
apply. Codex init and interactive migration can commit and apply locally before
publication. [Interactive migration](#interactive-migration-command) may fetch
and fast-forward within its documented bounds and leaves pushing to you.

## Local harness verification

Ferry confirmed installing and running AEC with **both Codex and GitHub Copilot
CLI on Windows x64 and Linux ARM64**. Both harnesses were also verified on two
Macs. See the earlier [AEC 3.2 verification record](https://github.com/ferrywlto/ai-env-as-code/issues/35),
[Windows hands-on checks](https://github.com/ferrywlto/ai-env-as-code/issues/39#issuecomment-7567981924),
and [Linux enrollment follow-up](https://github.com/ferrywlto/ai-env-as-code/pull/61).

On Windows, Codex’s default shell may explain differences from commands run in
a standalone terminal. See [how to check the Windows shell and PATH](development.md#verify-the-windows-installation).

### Installer smoke tests

| Platform | Test results |
|---|---|
| macOS ARM64 | AEC 3.4 Native AOT installer and migration smoke passed locally. The [3.3 hosted run](https://github.com/ferrywlto/ai-env-as-code/actions/runs/48860230340) stopped before installer checks. |
| Linux ARM64 | The [AEC 3.3 hosted run](https://github.com/ferrywlto/ai-env-as-code/actions/runs/48860232139) passed Native AOT build and installer smoke. The AEC 3.4 installer smoke also passed locally with the managed CLI. |
| Windows x64 | The [AEC 3.2 installer smoke](https://github.com/ferrywlto/ai-env-as-code/actions/runs/47241143710) passed. The [AEC 3.3 run](https://github.com/ferrywlto/ai-env-as-code/actions/runs/48860230607) and [baseline](https://github.com/ferrywlto/ai-env-as-code/actions/runs/48860690429) stopped at the portable lifecycle step. |

## Version history

| CLI | Milestone |
|---|---|
| 3.4 | Refreshed setup and command documentation. |
| 3.3 | Guided setup improvements and `.aec-data-format` for fresh migrations. |
| 3.2 | Bulk apply for enrolled providers and platform build-and-install helpers. |
| 3.0–3.1 | Provider-first commands, bundled skill maintenance, and dependency audit. |

See [Git history](https://github.com/ferrywlto/ai-env-as-code/commits/main/) for
earlier milestones.

<a id="approved-development-decisions"></a>

## Current boundaries

AEC manages local Codex and GitHub Copilot CLI files. It scaffolds manual
ChatGPT backup files. It leaves cloud harness configuration, Claude, Gemini,
and automatic ChatGPT capture or deployment outside its scope. Build installers
from source. Source writes use only the selected data repository.

## Build, test, and run

See the [build and test guide](development.md) for prerequisites, install
commands, platform limitations, regression tests, and troubleshooting.

<a id="test-strategy-and-expected-duration"></a>
<a id="experimental-native-aot-build-on-windows-x64"></a>
<a id="experimental-native-aot-build-on-ubuntu-linux-arm64"></a>
<a id="native-aot-on-apple-silicon-macos"></a>
<a id="codex-cannot-find-a-newly-installed-aec"></a>

## License

[GNU Affero General Public License v3.0](../LICENSE).

## Landing page

The [landing page](index.html) is served from the `docs/` directory.
