# Implementation Checklist

## Current progress

- [x] **Refresh the AEC 3.2 documentation and landing page.**
  [#37](https://github.com/ferrywlto/ai-env-as-code/issues/37) covers the
  install and apply workflow, personal skill commands, and platform verification.
  Ferry approved the documentation.
- [x] **Apply committed instructions across enrolled providers.**
  [#35](https://github.com/ferrywlto/ai-env-as-code/issues/35) merged in
  [PR #36](https://github.com/ferrywlto/ai-env-as-code/pull/36). Ferry verified
  3.2 with both local harnesses on two Macs. Linux ARM64 and Windows x64 passed
  automated smoke checks.
- [x] **Land the provider-first CLI.** #26 and #27 merged in
  [PR #30](https://github.com/ferrywlto/ai-env-as-code/pull/30).
- [x] **Back up and apply personal skills in bulk.**
  [#24](https://github.com/ferrywlto/ai-env-as-code/issues/24) merged in
  [PR #31](https://github.com/ferrywlto/ai-env-as-code/pull/31). The issue
  records macOS ARM64 discovery from both personal directories and invocation
  checks using disposable project-local copies.
- [x] **Audit external file dependencies of enrolled skills.**
  [#32](https://github.com/ferrywlto/ai-env-as-code/issues/32) adds
  `aec skills audit` in v3.1.0-alpha.1. All 795 routine tests passed.
  An isolated smoke check grouped the nine `CONVENTIONS.md` references from
  the fetched skills. Ferry approved the implementation.
- [ ] **Publish the official 2.0 release.** Version `2.0.0` is already merged
  and Ferry verified the migrated Codex setup. GitHub publication awaits
  Ferry's request. See the [draft release notes](docs/release-notes-2.0-draft.md).
- [x] **Real harness instruction verification on macOS.** Ferry verified
  Codex and Copilot CLI on a second Mac. The
  [support matrix](docs/reference.md#local-harness-verification) reflects the
  verification recorded in [#4](https://github.com/ferrywlto/ai-env-as-code/issues/4).

See the [product roadmap](README.md#product-roadmap) for planned work.

Keep the next action and any blocker here. Keep acceptance criteria and review
in tickets, test commands in the [development guide](docs/development.md), and
completed work and evidence in [Git history](https://github.com/ferrywlto/ai-env-as-code/blob/9b4ad529f07f38639304270f3198ba21579853b0/IMPLEMENTATION_CHECKLIST.md).
