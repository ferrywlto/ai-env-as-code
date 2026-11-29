# Implementation Checklist

## Current progress

- [x] **Land the provider-first CLI.** #26 and #27 merged in
  [PR #30](https://github.com/ferrywlto/ai-env-as-code/pull/30).
- [ ] **Back up and apply personal skills in bulk.**
  [#24](https://github.com/ferrywlto/ai-env-as-code/issues/24) implements both
  commands on `24_bulk_skill_management`. The routine Debug suite passed all
  793 tests. Codex CLI `0.167.0-alpha.3.2` and Copilot CLI `1.0.117` discovered
  the generated greeting skill in isolated personal homes. Codex passed both
  explicit and ordinary prompt checks with a disposable project-local copy.
  Both commands now skip missing personal skill directories and include
  skills left after uninstall. All 22 focused skill and CLI help tests passed.
  Ferry approved the implementation. Copilot could not authenticate for the
  prompt checks. Finish those checks in a signed-in Copilot CLI session.
- [ ] **Publish the official 2.0 release.** Version `2.0.0` is already merged
  and Ferry verified the migrated Codex setup. GitHub publication awaits
  Ferry's request. See the [draft release notes](docs/release-notes-2.0-draft.md).
- [ ] **Real harness verification after 2.0.** Verify Codex and Copilot CLI
  separately and update the support matrix. See [#4](https://github.com/ferrywlto/ai-env-as-code/issues/4).

See the [product roadmap](README.md#product-roadmap) for planned work.

Keep the next action and any blocker here. Keep acceptance criteria and review
in tickets, test commands in the [development guide](docs/development.md), and
completed work and evidence in [Git history](https://github.com/ferrywlto/ai-env-as-code/blob/9b4ad529f07f38639304270f3198ba21579853b0/IMPLEMENTATION_CHECKLIST.md).
