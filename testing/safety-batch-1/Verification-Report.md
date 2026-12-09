# Safety Fix Batch 1 — verification handoff

Date: 2026-12-03. Authorized order followed: **QA-002 -> QA-001 -> QA-006**. Each defect's focused green and prior relevant tests passed before the next defect began. Work is stopped for independent Senior QA review; the general feature-development hold remains active.

## Final classifications

| Defect | Result | Verified scope | Remaining boundary |
|---|---|---|---|
| QA-002 — package path containment | **CONTAINED** | Canonical directory-boundary checks; unsafe root/relative/version paths and existing junction traversal rejected before filesystem mutation. All planned version rewrites are validated eagerly, including temporary paths. | Preflight validation is not handle-based, race-free filesystem containment. A privileged/concurrent process could replace directories after validation. No general filesystem-security closure claimed. |
| QA-001 — Prepared/Live protection | **CONTAINED** | Entire selected folder rejected if any modeled affected version is Prepared/Live in the tracked graph or fresh persisted query. Includes stale EF contexts, caller-owned unsaved changes, mixed-version folders and same-day requests. | No open/viewed-state detector, OS file leases, playback integration or cross-process state-transition serialization. A later protection transition after preflight is not coordinated by this change. |
| QA-006 — invalid target day | **FIXED** | Zero/negative targets rejected before database/path access; both public day-path builders reject them. Valid positive day behavior preserved, including `int.MaxValue`. | This validates positivity, not membership in an authoritative event calendar. No unsupported maximum or agenda integration added. |

These classifications distinguish the demonstrated static-state fixes from broader safety guarantees. Neither QA-002 nor QA-001 is represented as fully closed for production use.

## Evidence and red/green results

Original reproduction/evidence was inspected before each stage: [original defect register](../qa-audit-20261202/Defects.md), [original probes](../qa-audit-20261202/ServiceProbes/Program.cs), [original observations](../qa-audit-20261202/service-probes-final.json). QA-002 corresponds to MOVE03, QA-001 to MOVE01, QA-006 to MOVE02.

| Stage | Red against preceding implementation | Focused green | Relevant regression gate before continuing |
|---|---|---|---|
| QA-002 | [15 failed, 2 passed](qa002-red-confirmed.trx) | [17 passed](qa002-green.trx); extended to 28 QA-002 cases | [Existing package tests: 2 passed](qa002-existing.trx); [extended combined run: 30 passed](qa002-extended-green.trx) |
| QA-001 | [9 failed, 6 passed](qa001-red.trx) | [15 passed](qa001-green.trx) | [28 containment + 2 existing package tests: 30 passed](qa001-existing.trx) |
| QA-006 | [9 failed, 4 passed](qa006-red.trx) | [13 passed](qa006-green.trx) | [28 containment + 15 protection + 2 existing package tests: 45 passed](qa006-existing.trx) |

All focused/related runs above have zero skips. Red failures demonstrate missing guards/mutation or failure to reject, not successful safety behavior. For QA-002, an initial run's fixture cleanup obscured two junction assertions; the authoritative red rerun retained fixtures and reproduced all 15 expected failures. Both records remain available, with [initial red](qa002-red.trx) clearly distinguished from [confirmed red](qa002-red-confirmed.trx).

### Final build and full suite

- SDK 11.0.100; .NET 8 application and test targets; xUnit 2.5.3 / VSTest with Microsoft.NET.Test.Sdk 17.8.0. No test-runner or dependency changes.
- [Final clean solution build](final-build.txt): **0 warnings, 0 errors**. Initial test-only xUnit2009 style warnings (two) were corrected before the authoritative QA-002 red rerun; they are not hidden or counted as final warnings. Git's LF/CRLF advisory is not a compiler warning.
- [Complete unfiltered suite](full-regression.trx): **81 total, 77 passed, 0 failed, 4 skipped**; [console output](full-regression.txt). The solution has one .NET test project; this runs all its existing and new cases.
- All **56 new safety cases pass**: 28 containment, 15 protection, 13 target-day cases. Existing 21 passing cases remain passing, including the empty template test, which still provides no functional assurance.
- Four pre-existing skips remain unchanged: Cloud upload/independent podium verification; offline LAN interruption/retry; provisional reconciliation; durable attributed transfer history after restart. These are not operational coverage successes.
- Editor diagnostics: no errors in either changed production file or the new test file. Scoped `git diff --check` passes.
- Machine-readable [test summary](test-summary.json).

Commands (repository root):

```powershell
dotnet build AVSystem.sln --no-restore --no-incremental -t:Rebuild -p:OutputPath=bin/SafetyBatch1/
dotnet test tests/AVSystem.Core.Tests/AVSystem.Core.Tests.csproj --no-build --no-restore -p:OutputPath=bin/SafetyBatch1/ --logger "trx;LogFileName=full-regression.trx" --results-directory testing/safety-batch-1
```

Focused runs used `--filter "FullyQualifiedName~QA002"` (or QA001/QA006). Test/build binaries were placed in separate SafetyBatch1 output folders; no desktop process was relaunched or treated as a new runtime acceptance test.

## Rejected-operation non-mutation evidence

The shared regression assertion takes independent before/after snapshots and checks:

1. All seven local SQLite tables using a separate **read-only** context: events, speaker folders, presentations, versions, agenda items, audit events and sync queue.
2. Every tracked entity's original/current scalar values, modified flags and state. Unsaved caller-owned protection is not implicitly persisted, discarded or rewritten.
3. The entire QA fixture's directory entries, symbolic/junction targets and SHA-256 of each regular file, including SQLite bytes. Snapshot traversal does not follow reparse points.
4. The expected rejection exception. A thrown exception alone is insufficient if any snapshot changes.

The green cases establish unchanged fixture bytes, paths, identities, rows and tracked state. They do not assert unchanged OS access timestamps or ACLs, nor prove behavior under malicious concurrent changes.

Valid-operation checks cover actual file bytes and stable version IDs after reopening SQLite, valid same-day no-op, Windows separator normalization, all five unprotected states, unrelated protected doctor folders, and positive day formatting without a maximum.

Junction tests create actual NTFS junctions using `mklink /J` in unique QA-owned temporary directories, without elevation or production targets. All junction cases executed and passed; they were not skipped. Existing migration files were not edited or applied to production. New regression databases use `EnsureCreated` only inside their newly allocated fixtures.

Fixtures are retained for review after disposing connections. [Fixture root inventory](retained-fixtures.json) lists the new `technite-safety-batch1-*` directories. Early intentionally red runs changed only those test-created files/databases. No production event package or real presentation was used.

## Exact changed files

### Production — only two files

1. [DoctorFolderMoveService.cs](../../src/AVSystem.Infrastructure/Persistence/Local/DoctorFolderMoveService.cs)
   - QA-002: private canonical root/path/reparse guards; eager original/destination/temporary/version validation; refuse versions outside their doctor folder; apply only prevalidated rewrites.
   - QA-001: reject modeled tracked or persisted Prepared/Live state before directory creation/movement.
   - QA-006: reject non-positive days at method entry.
2. [EventPackageLayout.cs](../../src/AVSystem.Infrastructure/Persistence/Local/EventPackageLayout.cs)
   - QA-006 only: positive-day guards in the public day and doctor-path builders. Package naming, slugging and existing positive formatting unchanged.

### Tests and evidence

3. [DoctorFolderMoveSafetyTests.cs](../../tests/AVSystem.Core.Tests/DoctorFolderMoveSafetyTests.cs) — new; 56 cases plus isolated fixture/snapshot helpers.
4. [README.md](README.md) and this verification report — stage checkpoints, outcomes, limitations and handoff.
5. Generated evidence in this directory: red/green/related/full TRX files, their console logs, red/final build logs, source baseline/integrity JSON, test summary and retained-fixture inventory. These are evidence outputs, not production configuration. [Evidence inventory](evidence-inventory.json) gives exact filenames/hashes.

[Source integrity comparison](source-integrity.json) covers 50 pre-existing production input files and identifies exactly the two authorized production changes. EF entities/contexts, PostgreSQL code, SQLite/PostgreSQL migrations, WPF/screens/assets, unavailable adapters, project/dependency files and architecture documents remain unchanged. Existing tests were not weakened or deleted.

## Remaining risks and exclusions for independent review

- Filesystem validation and move are separate operations. Junction replacement/rename races, external ACL changes, hard-link policy and filesystem-handle containment have not been solved. Existing reparse paths are rejected conservatively, even if a caller intended a trusted junction-based data root.
- Protection validates stored/tracked Prepared/Live flags, not arbitrary application file handles. Later state transitions and out-of-band changes are not serialized with the move. No guarantee for unmodeled open/viewed presentations is claimed.
- Same-day calls now validate safety rather than bypassing guards. An unsafe/protected same-day request is rejected; a valid unprotected no-op is preserved.
- Existing directory move/SQLite compensation is not a crash-durable filesystem transaction. Power-loss recovery, interrupted compensation and caller reuse after unrelated save failures remain outside this batch.
- QA-003/004/005/007/008/009/010 remain open and unmodified. In particular, successful unprotected moves still do not fix agenda consistency or create audit history. The original multi-purpose MOVE01 probe now rejects Prepared state earlier; independent QA must use an unprotected fixture to investigate those unrelated remaining defects.
- Transfers, Cloud/LAN services, authentication, playback, live-control permissions, schema evolution, device enrollment, migrations and architecture changes remain out of scope and disabled/unimplemented as before.
- Laravel retains production AV Cloud API/PostgreSQL ownership; .NET retains native WPF/local SQLite ownership. No push, commit, deployment or production database operation was performed.

## Handoff

Independent Senior QA should review the changed code, rerun the focused and full tests in an isolated environment, and assess the stated containment boundaries. Green tests are not production readiness or authorization for more work. **Batch 1 is stopped; no next batch or feature implementation has begun.**
