# Authorized Safety Fix Batch 1

Scope: QA-002, then QA-001, then QA-006. No other fixes or features authorized.

Status: verification complete; implementation stopped for independent Senior QA review. See the [final verification report](Verification-Report.md). All new regression fixtures use unique temporary package roots and disposable SQLite databases; no production data or existing migrations are changed. Fixtures are retained after disposing database contexts, avoiding recursive cleanup across junctions in intentionally failing tests.

## QA-002 checkpoint — verified before starting QA-001

- [Confirmed red](qa002-red-confirmed.trx): 15 failing unsafe-input cases, 2 valid-operation passes, zero skips, against the original service.
- [Initial green](qa002-green.trx): all 17 pass. [Existing package tests](qa002-existing.trx): 2 pass.
- [Extended green](qa002-extended-green.trx): 28 QA-002 cases plus the 2 existing package tests pass, zero skips.
- Rejections compare all seven SQLite tables from an independent read-only context, tracked entity state, directory entries, link targets and SHA-256 of all fixture files (including SQLite bytes).
- Production change: canonical root/relative-path validation and eager validation of all original, destination, temporary and rewritten version paths in the move service. Rooted paths, traversal, sibling-prefix version paths, Windows aliases, volume roots and existing reparse traversal fail before filesystem mutation.
- Limitations: preflight checks do not provide handle-based atomic containment against a malicious concurrent filesystem substitution. No ACL, playback, schema, audit or crash-recovery changes. Status: **CONTAINED**, with tested static-path cases fixed; no race-free filesystem guarantee claimed.
- Initial red-run cleanup obscured two junction assertions; retained as `qa002-red.trx`. The authoritative red rerun removed cleanup and reproduced all 15 failures. Initial test build had two xUnit style warnings, corrected before the authoritative red/green runs; no product warning was introduced.

## QA-001 checkpoint — verified before starting QA-006

- [Red](qa001-red.trx): 9 protected-state failures and 6 valid-operation passes, zero skips.
- [Green](qa001-green.trx): all 15 pass. [Prior containment and existing package tests](qa001-existing.trx): all 30 pass.
- Production change: reject the entire move before filesystem mutation if either the tracked graph or a fresh persisted-state query reports any Prepared/Live version in the selected doctor folder. Other doctor folders do not block an unrelated move. Same-day requests cannot bypass the guard.
- Rejections preserve file bytes, all SQLite rows, directory layout and tracked values/states, including caller-owned unsaved protection changes. Persisted protection is honored even with a stale EF context.
- Limitations: this checks modeled Prepared/Live states at preflight; it does not detect arbitrary open/viewed files or serialize later state transitions across processes. No playback or OS file-lease mechanism was introduced. Scope status will be assessed in the final report; broader live-file safety remains incomplete.

## QA-006 checkpoint — verified after QA-001

- [Red](qa006-red.trx): 9 invalid-input failures, 4 valid-positive passes, zero skips.
- [Green](qa006-green.trx): all 13 pass. [All prior containment/protection/package tests](qa006-existing.trx): all 45 pass.
- Production change: reject non-positive days at move entry before database/path access and in both public day-path builders. Positive days through `int.MaxValue` remain valid; no event-duration maximum is introduced.
- Invalid same-day values cannot bypass validation. Rejection snapshots verify no fixture mutation. Status: **FIXED** within this day-validation scope.

## Final gate

- [Clean solution build](final-build.txt): 0 warnings, 0 errors.
- [Unfiltered complete test suite](full-regression.trx): 81 total, 77 passed, 0 failed, 4 pre-existing skipped integration cases. Includes all 56 new safety cases.
- [Source integrity](source-integrity.json): exactly two production files changed out of 50 checked. WPF, EF entities/contexts, cloud code, migrations and assets unchanged.
- Remaining defects/features are not authorized for implementation. No push, deployment, production database access or desktop relaunch was performed. General development hold remains active.
