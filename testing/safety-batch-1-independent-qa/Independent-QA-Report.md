# Technite AV System Batch 1 independent QA retest

Date: 2026-12-03. **Batch 1 ACCEPTED within its authorized scope, with QA-001 and QA-002 remaining contained rather than fully closed.** This is service-level safety verification, not operational desktop or production acceptance. The development hold remains active.

## Verdicts

| Defect | Independent verdict | Demonstrated result | Requirement for broader closure |
|---|---|---|---|
| QA-002 package path containment | VERIFIED CONTAINED | Unsafe stored source/version paths and existing junction traversal reject before mutation; legitimate moves work. | Prevent or otherwise control concurrent external directory substitution between preflight and move; establish a filesystem security boundary and validate it independently. |
| QA-001 protected presentations | VERIFIED CONTAINED | Prepared/Live states in tracked or persisted versions reject the entire folder, including mixed presentations and stale contexts. | Coordinate protection transitions across processes and actual open/viewed/playback state with movement. Stored flags alone cannot provide these guarantees. |
| QA-006 invalid target days | VERIFIED FIXED | Zero and negative targets reject before database/path access; positive targets remain accepted with no invented maximum. | No remaining discrepancy within the authorized positivity requirement. Event-calendar membership is a separate requirement. |

No failed retest or new reproducible defect was found in this bounded execution. This does not close the other seven original defects or the missing integration capabilities.

## Environment and exact input identity

- Git HEAD: `595260856775e0e56824cae8e38331f6a277871d`. This is **not a clean committed Batch 1 revision**: the tested input is HEAD plus the existing working-tree changes.
- At entry, the tracked production changes were the [move service](../../src/AVSystem.Infrastructure/Persistence/Local/DoctorFolderMoveService.cs) and [package layout](../../src/AVSystem.Infrastructure/Persistence/Local/EventPackageLayout.cs); the [safety test file](../../tests/AVSystem.Core.Tests/DoctorFolderMoveSafetyTests.cs) was untracked. Prior QA artifacts also had tracked modifications and untracked additions. Full status is preserved in [environment](environment.json) and [final worktree](worktree-after.txt).
- Windows environment, SDK 11.0.100, Debug configuration, .NET 8 targets, xUnit 2.5.3, VSTest / Microsoft.NET.Test.Sdk 17.8.0. Repository and ancestor configuration checks found no global runner override or central build/package properties affecting detection.
- Clean solution rebuild used separate `bin/IndependentBatch1/` outputs. Both the test host's and independent probe's Infrastructure DLL match the rebuilt DLL SHA-256: `0A148FCDCA642D01CD757A3381FE3890DA56A55D90439A959BB35B7AEA1169D0`. See [assembly identity](assembly-identity.json).
- [Input baseline](inputs-before.json) and [final integrity check](input-integrity.json): **59 source/test/documentation inputs checked, zero changed during this retest**. The only authored files are QA automation and this report inside this new evidence directory. Existing product tests were not modified.
- No WPF process was launched or presented as retested: these defects are in the local service, not a connected desktop workflow. No PostgreSQL connection, production package, existing event database, upload, LAN transfer, playback, migration edit, push or deployment was used.

## Reviewed evidence and code

The [original defect register](../qa-audit-20261202/Defects.md), [original audit](../qa-audit-20261202/QA-Report.md), [original observations](../qa-audit-20261202/service-probes-final.json), and [original probe implementation](../qa-audit-20261202/ServiceProbes/Program.cs) establish the reproduction preconditions: MOVE03 escaped the package root, MOVE01 moved Prepared state, and MOVE02 accepted a negative day.

The [developer handoff](../safety-batch-1/Verification-Report.md) was reviewed as a claim to verify, not accepted as proof. All changed production code and the complete new safety tests were inspected, including their snapshot and junction helpers. The [local entities](../../src/AVSystem.Core/Domain/LocalEntities.cs), [SQLite context](../../src/AVSystem.Infrastructure/Persistence/Local/LocalDbContext.cs), and [existing package tests](../../tests/AVSystem.Core.Tests/LocalEventPackageTests.cs) were inspected for actual persistence and behavioral boundaries. Approved [architecture decisions](../../Docs/Architecture-Decisions.md) remain unchanged: Laravel owns production AV Cloud/PostgreSQL; .NET owns WPF/local SQLite.

Fresh results below replace reliance on the developer's green results. Historical red stages were not recreated by reverting production code.

## Fresh automated results

| Execution | Passed | Failed | Skipped | Evidence |
|---|---:|---:|---:|---|
| QA-002 focused regressions | 28 | 0 | 0 | [TRX](qa002.trx), [console](qa002.txt) |
| QA-001 focused regressions | 15 | 0 | 0 | [TRX](qa001.trx), [console](qa001.txt) |
| QA-006 focused regressions | 13 | 0 | 0 | [TRX](qa006.trx), [console](qa006.txt) |
| Existing package regressions | 2 | 0 | 0 | [TRX](existing-package.trx), [console](existing-package.txt) |
| Full available .NET suite | 77 | 0 | 4 | [TRX](full-suite.trx), [console](full-suite.txt) |
| Separate QA-owned service probes | 34 | 0 | 0 | [results](independent-results.json), [console](independent-probes.txt) |

Focused tests are subsets of the full suite; counts must not be summed as unique coverage. The additional 34 probes are separate scenarios, not xUnit cases. The suite contains an empty template test and rule tests using in-memory sources; their passes do not establish operational integrations.

[Clean build](clean-build.txt): **0 warnings, 0 errors**. [Independent probe build](probe-build.txt): **0 warnings, 0 errors**. Scoped whitespace validation passed; Git emitted only LF/CRLF working-copy advisories, not compiler warnings.

The four [skipped scenarios](skipped-tests.json) are Cloud upload and independent podium verification, interrupted offline LAN retry, provisional-version reconciliation, and durable attributed transfer history after restart. Their required implementations/contracts are absent. Skips are not passes. The TRX aggregate `notExecuted` attribute misleadingly reports zero; [test summary](test-summary.json) counts the four individual `NotExecuted` results, consistent with the console.

## Independent filesystem and database observations

The separate [QA probe](Probes/Program.cs) allocates one new temporary outer root and 34 case directories. Every database is newly created there using `EnsureCreated`, never an existing package. Exact retained fixture locations are in [independent results](independent-results.json). Nothing was recursively deleted.

Before and after every service call, the probe records:

- Raw ordered SQLite rows from all seven tables through a separate read-only connection, with populated audit and queue sentinel rows as well as event/folder/presentation/version/agenda rows.
- Directory entries, link targets without following them, and SHA-256 hashes of regular files, including SQLite files and QA-owned sibling sentinels.
- Tracked entity states, original/current scalar values and modification flags.
- The expected/actual exception, day, root argument, and pass/fail outcome.

**All 31 rejected operations had identical before/after snapshots.** Exceptions alone were not sufficient for a pass. Three permitted move/no-op scenarios independently checked real payload SHA-256, stable version and presentation linkage, persisted target day, and source/destination behavior. The valid same-day call had an identical snapshot.

Representative complete evidence:

| Area | Reproduction and observation | Before and after evidence |
|---|---|---|
| Root escape | Stored `../package-sibling` with an actual outside sentinel rejects; sibling remains untouched | [source parent](source-parent.json) |
| Rooted paths | Absolute source/version, UNC source/version and drive-relative source reject without network access | [absolute source](source-absolute.json), [UNC source](source-unc.json), [UNC version](version-unc.json) |
| Traversal and boundary | Even contained parent traversal rejects; doctor-folder sibling prefix is not accepted as a descendant | [contained traversal](source-contained-parent.json), [sibling prefix](version-sibling-prefix.json) |
| Eager validation | A second unsafe version rejects the whole operation; no partial first-version rewrite or parent creation | [second version](second-version-unsafe.json) |
| Actual NTFS reparse points | Source, destination, version subtree and package-root ancestor junctions reject | [source](junction-source.json), [destination](junction-destination.json), [version](junction-version.json), [root ancestor](junction-root-ancestor.json) |
| Invalid package roots | Volume root, file root and relative root reject without mutation | [volume](invalid-root-volume.json), [file](invalid-root-file.json), [relative](invalid-root-relative.json) |
| Persisted protection | Prepared and Live reject the entire selected folder | [Prepared](persisted-prepared.json), [Live](persisted-live.json) |
| Tracked protection | Unsaved tracked Prepared/Live and a newly added unsaved protected version reject without implicit persistence | [tracked Prepared](tracked-prepared.json), [tracked Live](tracked-live.json), [new version](unsaved-new-protected-version.json) |
| Mixed folder | Available first presentation plus protected second presentation rejects entirely | [mixed presentations](mixed-presentations.json) |
| Stale contexts | Separately persisted Live rejects despite tracked Available; locally cleared Available does not bypass persisted Prepared | [stale Live](stale-persisted-live.json), [cleared Prepared](tracked-cleared-persisted-prepared.json) |
| Same-day guard | Protected same-day request rejects, rather than bypassing protection as a no-op | [protected same day](protected-same-day.json) |
| Invalid days | 0, -7 and minimum integer reject before mutation | [zero](day-zero.json), [negative](day-negative.json), [minimum](day-minimum.json) |
| Valid behavior | Positive move, same-day no-op, and maximum positive integer preserve bytes and identity | [move](valid-move.json), [no-op](valid-noop.json), [maximum](valid-max-day.json) |

The focused regressions additionally executed all five unprotected states, unrelated protected folders, Windows separator normalization, same-day unsafe path rejection, trailing dots/spaces, alternate streams, and both public day-path builders. A null database/invalid-root regression confirms day zero is rejected before database or path access.

## Preflight ordering and remaining safety limits

Source inspection confirms that source, destination, randomly named temporary directory, original versions, rewritten destination versions and temporary version paths all pass the private resolver before `Directory.CreateDirectory`, transaction creation or `Directory.Move`. The version projection is eagerly materialized with `ToArray`; the multi-version rejection probe verifies no partial mutation. Both same-day and real move requests pass these guards.

The random temporary pathname cannot be deterministically pre-populated without instrumentation or a race. Its resolver call and ordering were verified by code inspection, not by claiming an independently intercepted temporary-path attack. Rewritten paths derive from validated descendants and are checked again. There was no concurrent external-substitution test, and no claim of race-free containment.

The filesystem checks inspect existing reparse points and package-root ancestors conservatively. They are not OS-handle containment, ACL hardening, hard-link policy or an atomic filesystem/SQLite transaction. A privileged or concurrent process may change the tree after validation. Crash/power-loss recovery and failed compensation are not covered.

Protection checks modeled Prepared/Live state in both the EF graph and a fresh database query, including another context's earlier persisted transition. They do not serialize a later protection transition with movement, detect a real open/viewed file, acquire playback leases or protect arbitrary cross-process access. Full QA-001 closure needs an approved lifecycle/coordination design and separate acceptance tests.

No file metadata/ACL/access-time equivalence is asserted; rejection evidence covers bytes, names/paths, links, rows and tracked state. This verification does not make successful moves fix known agenda-day inconsistency or missing audit records.

## Exact execution commands

From repository root, with console output retained in the linked logs:

```powershell
dotnet --version
git rev-parse HEAD
git status --short
dotnet build AVSystem.sln --no-restore --no-incremental -t:Rebuild -p:OutputPath=bin/IndependentBatch1/
dotnet test tests/AVSystem.Core.Tests/AVSystem.Core.Tests.csproj --no-build --no-restore -p:OutputPath=bin/IndependentBatch1/ --filter 'FullyQualifiedName~QA002' --logger 'trx;LogFileName=qa002.trx' --results-directory testing/safety-batch-1-independent-qa
dotnet test tests/AVSystem.Core.Tests/AVSystem.Core.Tests.csproj --no-build --no-restore -p:OutputPath=bin/IndependentBatch1/ --filter 'FullyQualifiedName~QA001' --logger 'trx;LogFileName=qa001.trx' --results-directory testing/safety-batch-1-independent-qa
dotnet test tests/AVSystem.Core.Tests/AVSystem.Core.Tests.csproj --no-build --no-restore -p:OutputPath=bin/IndependentBatch1/ --filter 'FullyQualifiedName~QA006' --logger 'trx;LogFileName=qa006.trx' --results-directory testing/safety-batch-1-independent-qa
dotnet test tests/AVSystem.Core.Tests/AVSystem.Core.Tests.csproj --no-build --no-restore -p:OutputPath=bin/IndependentBatch1/ --filter 'FullyQualifiedName~LocalEventPackageTests' --logger 'trx;LogFileName=existing-package.trx' --results-directory testing/safety-batch-1-independent-qa
dotnet test tests/AVSystem.Core.Tests/AVSystem.Core.Tests.csproj --no-build --no-restore -p:OutputPath=bin/IndependentBatch1/ --logger 'trx;LogFileName=full-suite.trx' --results-directory testing/safety-batch-1-independent-qa
dotnet restore testing/safety-batch-1-independent-qa/Probes/IndependentProbes.csproj --source src/AVSystem.Infrastructure/bin/IndependentBatch1/ --ignore-failed-sources
dotnet build testing/safety-batch-1-independent-qa/Probes/IndependentProbes.csproj --no-restore -p:OutputPath=bin/IndependentBatch1/
dotnet testing/safety-batch-1-independent-qa/Probes/bin/IndependentBatch1/IndependentProbes.dll testing/safety-batch-1-independent-qa
git diff --check -- src tests
```

The QA-only restore used cached dependencies and a local source, without new package versions. The probe project is outside the solution and production test project. Commands above list the executions for reproduction; timestamps in evidence provide actual timing. Do not overwrite this evidence directory for a future run; use a new destination.

## Acceptance and next remediation recommendation

Accept Batch 1's scoped safeguards. Keep QA-001/QA-002 open as **verified contained**, and close only QA-006 within the tested positive-day requirement. Production readiness remains rejected by the wider unresolved defects and missing operational services.

Recommend a separately authorized next batch for **QA-003 default-version ownership** (wrong-presentation integrity) and **QA-009 misleading offline availability** (operator safety). Require failing isolated regressions first, a non-destructive approach compatible with the migration hold, and truthful unavailable-state assertions. This recommendation does not approve a schema change, enable transfers or authorize development. QA-004/005/007/008/010 remain open for subsequent triage.

Retest stopped. No Batch 2, product fix, UI change, production database operation, migration change, commit, push or deployment was performed.
