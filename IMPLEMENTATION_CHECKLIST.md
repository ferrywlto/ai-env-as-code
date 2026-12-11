# Implementation Checklist

## Current progress

- [x] **Refresh and shorten the AEC 3.4 documentation.**
  [#63](https://github.com/ferrywlto/ai-env-as-code/issues/63) updates the CLI
  to `3.4.0` and condenses the public guides and landing page. Three version
  tests and the local macOS ARM64 Native AOT installer and migration smoke
  passed. The landing page includes the product roadmap and harness-by-platform
  matrix. Internal links and desktop and mobile layouts were checked. Aligned
  the generated uninstaller names, verified the Linux ARM64 smoke with the
  managed CLI, and parsed the Windows scripts with PowerShell. Ferry approved
  the changes and authorized merging.

- [x] **Rename the AEC data format marker and bump the CLI to 3.3.**
  [#53](https://github.com/ferrywlto/ai-env-as-code/issues/53) writes
  `.aec-data-format` on fresh migration and recognizes either committed marker
  for data format `2.0`. On macOS ARM64, 65 focused migration tests and three
  version tests passed. The built executable reported `3.3.0-alpha.1`.
  Updated the public docs and three installer smoke scripts. Ferry approved
  the marker slice and authorized merging. The personal data repository rename
  is a separate step.

- [x] **Verify first-time Linux ARM64 enrollment.**
  Ferry confirmed that guided setup created the Linux ARM64 platform policy.
  [#42](https://github.com/ferrywlto/ai-env-as-code/issues/42) adds regression
  coverage for the missing-policy and existing-policy paths and documents the
  review, apply, and status flow. Close the issue after this follow-up merges.

- [x] **Document switching data repositories after guided init.**
  [#59](https://github.com/ferrywlto/ai-env-as-code/issues/59) adds the two-harness
  switch procedure to the reference and links to it from guided setup in the
  README and landing page. The enrollment docs direct users to guided init
  and label the manual migration flag as legacy. Both path confirmations,
  apply, and provider status passed with the installed CLI and disposable
  macOS homes. Ferry approved the documentation.

- [ ] **Confirm repository changes during fresh guided setup.**
  [#57](https://github.com/ferrywlto/ai-env-as-code/issues/57) accepts supported
  portable instruction blocks when preparing a new repository. Guided setup
  confirms each existing binding change before its setup commit. On macOS
  ARM64, 224 focused tests passed, including all six new cases. Next, review
  the change and repeat the Windows reproduction on the new build.

- [x] **Back up and apply personal skills through guided init.**
  [#54](https://github.com/ferrywlto/ai-env-as-code/issues/54) includes personal
  skills in first-machine review and deploys committed skills to attached
  harnesses after setup. Both path rebinding and skill replacement prompts
  show the accepted answers. On macOS ARM64, the 398-test unit and guided
  skills run and 120 focused path and provider tests passed. Ferry approved
  the implementation. The PowerShell attachment fixture awaits a Windows run.
  The issue stays open until the pull request merges.
- [x] **Apply committed instructions when guided init completes.**
  [#51](https://github.com/ferrywlto/ai-env-as-code/issues/51) uses the shared
  apply workflow after existing-repository setup finishes. On macOS ARM64,
  448 unit and focused regression tests passed. Ferry approved the
  implementation. The issue stays open until the pull request merges.
- [x] **Preserve live instruction edits during guided setup.**
  [#49](https://github.com/ferrywlto/ai-env-as-code/issues/49) adds checks before
  the setup commit and before each Codex or Copilot attachment. On macOS ARM64,
  394 unit tests and 57 enrollment and Copilot init tests passed, including
  edits during review and retrying an interrupted attachment. Ferry approved
  the implementation. The issue remains open pending pull request merge.
- [x] **Guide first-time setup from an empty data directory.**
  [#46](https://github.com/ferrywlto/ai-env-as-code/issues/46) prepares drafts
  for the selected local harnesses, regenerates targets for review, and commits
  and applies after approval. Setup resumes after an interrupted attachment.
  On macOS ARM64, 394 unit tests and 165 regression tests passed. Ferry approved
  the implementation. The issue remains open until its pull request merges.
- [ ] **Guide machine setup against an existing data repository.**
  [#45](https://github.com/ferrywlto/ai-env-as-code/issues/45) adds top-level
  init for local Codex and Copilot attachment and portable enrollment review.
  Provider-specific init remains available for targeted setup. Verify the
  reviewed change on the platform runners. Empty-directory setup follows in #46.
- [ ] **Fix Windows and macOS attachment in both directions.**
  [#40](https://github.com/ferrywlto/ai-env-as-code/issues/40) now recognizes
  recorded paths from either OS in Codex and Copilot blocks and reconstructs
  initialization history using the source path style. The
  [Windows and macOS smoke run](https://github.com/ferrywlto/ai-env-as-code/actions/runs/47538647255)
  passed attachment, apply, status, and personal-skill transfer in both directions
  using synthetic repositories initialized on each source OS. It verified the
  local path prompt on confirmation, refusal, and end of input. First-time Windows
  enrollment prepared a zero-byte policy and its target for review. Next, verify
  skill invocation in real Codex and Copilot sessions.
- [ ] **Fix Windows x64 build and install checks.**
  [#39](https://github.com/ferrywlto/ai-env-as-code/issues/39) has PowerShell 7
  and architecture checks, Native AOT linker guidance, and a Windows smoke
  check for the three script entry points under Windows PowerShell 5.1.
  All three scripts parse and reject macOS under PowerShell 7. Ferry verified
  the missing-linker guidance, AEC skill invocation in Windows Codex, and Git
  on the PATH inherited by Codex. The Windows instructions and verification
  evidence await final review in [PR #38](https://github.com/ferrywlto/ai-env-as-code/pull/38).
- [x] **Refresh the AEC 3.2 documentation and landing page.**
  [#37](https://github.com/ferrywlto/ai-env-as-code/issues/37) covers the
  install and apply workflow, personal skill commands, and platform verification.
  Ferry approved the initial documentation. The follow-up documents build
  prerequisites, Linux ARM64 harness verification, and Windows x64 install
  and skill verification.
- [x] **Apply committed instructions across enrolled providers.**
  [#35](https://github.com/ferrywlto/ai-env-as-code/issues/35) merged in
  [PR #36](https://github.com/ferrywlto/ai-env-as-code/pull/36). Ferry verified
  3.2 with both local harnesses on two Macs and on Linux ARM64. Linux ARM64
  and Windows x64 passed automated smoke checks.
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
