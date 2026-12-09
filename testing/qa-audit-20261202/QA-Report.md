# Technite AV System — independent evidence-based QA audit

Date: 2026-12-02. Verdict: **NOT READY for production or operational AV acceptance. Suitable only for limited prototype/safety-boundary UAT, with the defects and blocked coverage below explicitly acknowledged.**

This is an agent-executed native UI/service audit, not a human operator's manual sign-off. The earlier guided M01 still has no user observation and is not marked passed by this report. The implementation hold remains active. No fix, feature, production migration, deployment or architecture change was performed.

## 1. Evidence, environment and limits

- Fresh `dotnet build AVSystem.sln --no-restore --no-incremental -t:Rebuild -p:OutputPath=bin/QaAudit/`: zero warnings/errors; [build output](build.txt).
- Native executable: `src/AVSystem.Desktop/bin/QaAudit/AVSystem.Desktop.exe`. [Loaded assembly identity](build-identity.json) verifies QA-folder modules and their SHA-256 values, not just the window title. Initial capture process was 22328; the controlled restart ended with process 18976. See [restart result](RestartCheck-results.json), [close record](restart-close.json) and [final process manifest](final-process.json).
- Desktop DLL SHA-256: `AA3D01C2E6B48025ADE1539778781800E797EF79A0285073E205ED01A86B883A`; new compile timestamp 2026-12-02 14:18:35.4683915 UTC. Deterministic matching hashes are compatible with a genuine rebuild; timestamp/build output and loaded paths were checked together.
- Windows reports NT 10.0.26300.0; .NET SDK 11.0.100, application targets .NET 8 WPF. This is one Windows environment, not Windows 10/11 compatibility certification.
- DPI was not constant: an early manifest observed 144 DPI; later controlled captures report 96 DPI, 1360 x 820 client pixels, with a 480 x 500 narrow check. OS display settings were not changed by QA. Consult each `*-capture.json`; do not compare images as if all had identical scaling. No reference pixel-comparison or visual-conformance claim is made.
- Native testing uses UI Automation, Win32 common-dialog commands, and client-window capture. Later `native-*`, `verified-*` and restart images use PrintWindow rather than relying on desktop foreground ownership.
- [Source integrity](source-integrity.json): 54 production/test input files hashed before/after, zero changes. Restores/builds wrote normal generated outputs; new code is QA-only under this directory. No existing migrations or production/event databases were altered.
- Service probes allocate unique QA-owned temporary directories, retain their disposable databases/files, and never connect to PostgreSQL, R2, an AV API, a podium, OBS or a presentation application. Fixture location and observations are in [service evidence](service-probes-final.json).
- Previous QA reports were discovery aids only, not correctness evidence. Findings below derive from fresh execution and source inspection.

## 2. Discovery and implementation boundary

Reviewed the [PRD](../../../Docs/Technite-Audiovisual-System-PRD.md), [technical specification](../../../Docs/Technite-Audiovisual-System-Technical-Specification.md), [architecture](../../Docs/Database-and-Architecture.md), [approved decisions](../../Docs/Architecture-Decisions.md), [AV Operator assessment](../../Docs/AV-Operator-Module.md), and [manual checklist](../../Docs/Manual-Testing-Checklist.md), against the actual composition, controls, rules, entities, EF models, migrations and tests.

The repository contains native WPF, Core, Infrastructure, and xUnit projects. Infrastructure currently contains EF models and local package/move services, not the API/R2/OBS integrations suggested by its intended responsibilities. A workspace search found frontend package manifests but no Laravel application entry point or composer manifest. That does not establish what may be deployed outside this workspace. No separate operational Podium or Media Server controller, worker host, playback adapter, authenticated LAN receiver, identity adapter or cloud API implementation was found.

DEC-001 remains authoritative: Laravel owns production cloud API/PostgreSQL migrations; existing EF cloud artifacts are prototypes, not a second production owner. DEC-002's talk-to-many-presentations relationship is approved but not implemented. DEC-003 remains active despite permitted QA execution.

### Feature inventory

| Capability | Classification | Fresh evidence / actual scope |
|---|---|---|
| Shell navigation, sidebar collapse/expand | WORKING, local interaction only | Actual native routes enumerated; all opened and repeated twice. Does not make their workflows operational. |
| Brand/fonts/icons/layout | UI ONLY | Native assets displayed; no independent reference validation in this audit. Narrow overlap confirmed. |
| Overview event, LIVE/prepared speaker, file/health/readiness/sync counts | UI ONLY | Hardcoded in [shell](../../src/AVSystem.Desktop/LovableShell.cs); no event/provider selection. |
| Event selection/search | NOT IMPLEMENTED; operational test BLOCKED | Events route is a heading/description; navbar event control only navigates there. |
| Agenda snapshots, diff review and local overrides | NOT IMPLEMENTED | Cloud snapshot entities exist, but no importer, manifest adapter or UI workflow. |
| Talk/presentation/version relationships | PARTIAL | UUID entities/read models exist; no explicit cloud talk ownership or DEC-002 end-to-end model. |
| AV Operator event/day/hall controls | PARTIAL | Native disabled controls and scoped rule code; unavailable provider has no assignments. |
| Multi-hall authorization | PARTIAL; operational test BLOCKED | In-memory rule tests, not authenticated principals, device grants or receiver enforcement. |
| Presentation search/status filtering | PARTIAL | Native text input and all five filters respond; no populated production results available. |
| Missing presentation tracking | PARTIAL; operational test BLOCKED | Missing vs Unknown rule exists; no complete real talk manifest. |
| Local file selection | WORKING, narrowly scoped | Existing QA text file selected, path displayed, no dispatch; cancellation and navigation retention observed in initial native file run. No presentation validation implied. |
| Cloud/LAN/Auto choice | UI ONLY | All three options selectable; no route resolution/transport. |
| Upload, R2, Cloud delivery, LAN delivery | NOT IMPLEMENTED | Start permanently disabled; unavailable adapter rejects transfer. |
| Resume/retry, checksums on actual transferred bytes | NOT IMPLEMENTED | Evidence-comparison rule is not byte transfer/hash execution. |
| Podium readiness | PARTIAL | Empty read model/grid and availability warning; no device probe/receipt or readiness engine. |
| Durable transfer/audit history | NOT IMPLEMENTED | Empty history grid/type; no durable provider or outbox dispatcher. |
| Company identity, device certificates, offline leases | NOT IMPLEMENTED | No login/enrollment/validation adapter. No security penetration test possible against nonexistent endpoints. |
| Podium selection/preparation/playback/version promotion | NOT IMPLEMENTED | No operating role workflow; demo LIVE labels do not correspond to a running file. |
| Media Server monitoring/remote commands | UI ONLY / NOT IMPLEMENTED | Overview demonstrations and navigation; no supervisory control transport. |
| Timer/cues | UI ONLY | Buttons alter memory; Running counter unchanged across ten seconds. No monotonic clock or cue adapter. |
| OBS/logical outputs | UI ONLY | Connected/Running/Healthy/Unknown text is hardcoded, not receiver-confirmed. |
| Local package creation | PARTIAL; service behavior BROKEN in edge cases | Real isolated SQLite migration/service execution, repeat-event creation succeeds; same-name distinct-event collision fails. |
| Doctor-folder movement | PARTIAL / BROKEN | Real fixture move preserves IDs/files; protection, containment, day consistency and audit defects reproduced. |
| SQLite model | PARTIAL / BROKEN constraints | Real disposable persistence; cross-presentation default accepted, repeated-day speaker folder rejected. |
| PostgreSQL entities/migration | PARTIAL; deployment BLOCKED | Source/model review only. No production connection or migration execution. |
| Recovery/export/restore, completed-event read-only enforcement | NOT IMPLEMENTED | Placeholder route / enum fields without operational services. |
| Installer/update signing, background worker and deployment hardening | NOT IMPLEMENTED in inspected workspace | No installed-production/upgrade/security acceptance performed. |

## 3. Sidebar-by-sidebar evidence

Direct UIA enumeration returned **16 items**, preserved in [actual navigation](actual-navigation.json). Visible groups are WORKSPACE, OPERATIONS, ADMINISTRATION and AV OPERATOR; custom heading rendering is not itself a selectable route.

Every row below was opened, captured, left and revisited. Generic navigation is WORKING; the screen's business functionality has its own classification. Placeholder pages expose only the shared shell controls, not hidden operational actions.

| Group / item | Initial state and business classification | Evidence |
|---|---|---|
| WORKSPACE / Overview | Demo dashboard; UI ONLY | [capture](route-01.png), [all controls](route-01-uia.json) |
| Events | Heading + API-search description; NOT IMPLEMENTED workflow | [capture](route-02.png), [controls](route-02-uia.json) |
| Live Control | Heading + unavailable-until-event/setup description; NOT IMPLEMENTED | [capture](route-03.png), [controls](route-03-uia.json) |
| Agenda | Heading + future synchronized agenda description; NOT IMPLEMENTED | [capture](route-04.png), [controls](route-04-uia.json) |
| Presentations | Heading + future versions/files description; NOT IMPLEMENTED | [capture](route-05.png), [controls](route-05-uia.json) |
| Speakers | Heading + future assigned-session description; NOT IMPLEMENTED | [capture](route-06.png), [controls](route-06-uia.json) |
| OPERATIONS / Devices | Heading + future registered-health description; NOT IMPLEMENTED | [capture](route-07.png), [controls](route-07-uia.json) |
| Synchronization | Heading + future downloads/retries description; NOT IMPLEMENTED | [capture](route-08.png), [controls](route-08-uia.json) |
| Readiness | Heading + future checklist description; NOT IMPLEMENTED | [capture](route-09.png), [controls](route-09-uia.json) |
| OBS & Outputs | Heading + future OBS/logical-output description; NOT IMPLEMENTED | [capture](route-10.png), [controls](route-10-uia.json) |
| Timers & Cues | Heading + future timer description; NOT IMPLEMENTED | [capture](route-11.png), [controls](route-11-uia.json) |
| Recovery | Heading + future export/restore description; NOT IMPLEMENTED | [capture](route-12.png), [controls](route-12-uia.json) |
| ADMINISTRATION / Audit Log | Heading + future queued-audit description; NOT IMPLEMENTED | [capture](route-13.png), [controls](route-13-uia.json) |
| Users & Roles | Heading + future role description; NOT IMPLEMENTED | [capture](route-14.png), [controls](route-14-uia.json) |
| Settings | Heading + future settings description; NOT IMPLEMENTED | [capture](route-15.png), [controls](route-15-uia.json) |
| AV OPERATOR / AV Operator | Five genuine native tabs with unavailable data; PARTIAL | [capture](route-16.png), [controls](route-16-uia.json) |

### Interaction-level results

| Enabled interaction | Observed response / persistence | Classification |
|---|---|---|
| Each sidebar item; collapse and expand | Navigates/changes shell width; no operational records created | WORKING local UI |
| Sidebar and workspace scrolling | Independent scrollbars present; full keyboard/scrollbar-button accessibility not exhaustively exercised | PARTIAL QA coverage |
| Navbar event name; Event details | Events placeholder; no search/picker | UI ONLY business action; WORKING navigation |
| Grand Ballroom/Hall B selector | Hall B retained after navigation, reset to Grand Ballroom on restart; Hall C remains source-reviewed, not separately accepted | UI ONLY |
| Online/Offline | Changes local labels/counts/banner, not network; resets Online on restart | UI ONLY; misleading unavailable-state banner defect |
| Notifications | Static overlay opens/closes, no real notification source | UI ONLY |
| Help | Static prototype support overlay opens/closes | UI ONLY |
| Navbar/side profile | Hardcoded Mohamed Ali overlay outside module; disabled unauthenticated profile inside module | UI ONLY outside; WORKING fail-closed UI inside |
| Readiness check | Navigates to Readiness heading, does not execute checks | UI ONLY |
| Open live control, Podium view, Remote assist | Each navigates to Live Control placeholder; no remote session | UI ONLY |
| Close presentation | Warning overlay only, no actual playback close | UI ONLY |
| View agenda | Agenda placeholder | UI ONLY |
| Timer minus/plus/Pause/Resume/stop | Local seconds and paused flag; no automatic countdown; state resets on restart | UI ONLY |
| Timer settings | Timers & Cues placeholder | UI ONLY |
| Device health View all | Devices placeholder | UI ONLY |
| OBS Details; Output details | OBS & Outputs placeholder | UI ONLY |
| Synchronization-failure alert; agenda-change alert | Synchronization/Agenda placeholder respectively; no retry or diff review | UI ONLY |
| View audit log | Audit Log placeholder; static activity unchanged | UI ONLY |
| AV Operator five tabs | Native tab selection with relevant empty grids/controls | WORKING tab interaction; PARTIAL workflows |
| Refresh assignments (five repeated clicks) | Returns explicit unavailable state; no fixture rows or fabricated identity | WORKING unavailable boundary; real assignment load BLOCKED |
| Event, day, halls and talk selectors | Disabled without authenticated source | WORKING UI guard; selection workflow BLOCKED |
| Search | Empty, no-match, markup-like text and 4,096-character suffix accepted without observed freeze | PARTIAL; populated/large-list behavior BLOCKED |
| All/Missing/UploadedNotVerified/VerifiedFiles/Failures | All five actually selected; empty unavailable grid | PARTIAL |
| Auto/Cloud/DirectLan | Each selected, Start remained disabled | UI ONLY choice; WORKING disabled boundary |
| Select local file | QA fixture path shown, retained across navigation, reset after restart | WORKING picker/path behavior only |
| Start upload / transfer | Disabled with file selected and all routes | WORKING guard; NOT IMPLEMENTED transfer |
| Readiness/history grids | Empty with explicit unavailable warnings; no durable evidence | PARTIAL structures; operational workflow BLOCKED |
| Grid column/scroll/sort affordances | Empty native grids only; populated sorting/editing correctness not accepted | BLOCKED for data behavior |

Initial/native interaction log: [All-results](All-results.json). Follow-up filter/route/timer observations: [additional UI results](additional-ui-results.json). File-picker evidence: [initial native run](file-picker-initial-results.json), [selected file](native-file-selected.png) and [path after return](native-file-return.png). See limitations below before interpreting raw PASS/FAIL flags.

## 4. Data, persistence and resilience

The [composition root](../../src/AVSystem.Desktop/MainWindow.xaml.cs) injects only the unavailable AV Operator service. The shell never obtains its Overview data from SQLite/PostgreSQL. No current screen calls package creation or doctor movement. Those services were called only by the isolated QA console.

| State/data | Actual backing | Fresh persistence observation |
|---|---|---|
| Overview event/speaker/device/OBS/output/activity values | Constants in shell/view model | Recreated defaults after restart, not imported operational records |
| Hall/connectivity/timer | In-memory shell fields | Navigation retains; restart resets |
| AV Operator file path/route/search/filter | In-memory view/application model | File path and route reset; no transfer history appears after restart |
| Assignments/talks/history | Unavailable-service adapter | Empty; no real event/hall/device authorization evidence |
| Package metadata and moved version paths | SQLite in unique QA temp directories | Existing service performs real writes, migrations and filesystem moves; defects below |
| Cloud metadata/R2/device observations | No connected adapter | BLOCKED; no deployment/persistence inference from entity definitions |

Controlled restart [P01/P03/P02](RestartCheck-results.json) confirms default Grand Ballroom/Online/Running/12:34, no file selected, route Auto, and explicit missing durable audit provider. This is evidence of non-persistence of demo state, not successful offline recovery. [Restart capture](after-restart.png), [module after restart](operator-after-restart.png).

Package service probes: repeat same external event returns one row and applies the existing local migration to a new disposable database; target-folder collision is rejected with source preserved. Prepared-state move preserves entity IDs and fixture bytes but incorrectly changes protected placement. Same name/year distinct event cannot obtain a separate package. No real SHA verification is claimed: fixture metadata deliberately contains dummy hashes.

No reproducible application crash/freeze was established in completed interactions; this is not a stability certification. [Windows application events](application-events.json) contain no matching AVSystem error entry in the queried audit interval. One early process disappeared between harness calls without a captured cause; do not treat absence of an event as proof it did not crash, or invent a root cause. A later controlled restart was successful.

## 5. Defects versus missing features

**10 confirmed defects: 4 High, 5 Medium, 1 Low.** Detailed preconditions, steps, actual/expected behavior, requirement mapping, reproducibility and scope are in the [defect register](Defects.md). None has been repaired.

| ID | Severity | Confirmed defect |
|---|---|---|
| QA-001 | High | Folder move permits a Prepared version to move |
| QA-002 | High | Relative source path escapes package-root boundary |
| QA-003 | High | SQLite accepts a default version owned by a different presentation |
| QA-004 | Medium | Distinct events sharing name/year collide in one package and fail |
| QA-005 | Medium | Move updates folder day but leaves linked local agenda day stale |
| QA-006 | Low | Negative target day accepted, generating Day--01 |
| QA-007 | Medium | Newly created unsynchronized package receives a synchronization-success timestamp |
| QA-008 | Medium | AV Operator navbar overlaps at supported minimum width |
| QA-009 | High | Unavailable AV Operator inherits demo offline banner claiming synchronized presentations |
| QA-010 | Medium | Successful doctor-folder move creates no audit record |

The following are **missing capabilities / blockers, not fabricated bug executions**: login/enrollment, authenticated assignment source, stable upstream talk/session mapping, DEC-002 persistence, transfers, R2 validation, independent podium receipt, durable journal/reconciliation/history, actual playback/timer/cues, operational worker, OBS adapter, remote consent/control, readiness engine, recovery and completed-event policy. Multi-day folder cardinality is a confirmed schema limitation and requirements gap, not proof that a real multi-day event failed in the desktop.

## 6. Automated test review

Runner detected from project/config inspection: VSTest, xUnit 2.5.3, Microsoft.NET.Test.Sdk 17.8.0, net8.0. No MTP configuration found. Fresh command:

```powershell
dotnet test tests/AVSystem.Core.Tests/AVSystem.Core.Tests.csproj --no-build --no-restore -p:OutputPath=bin/QaAudit/ --logger "trx;LogFileName=qa-regression.trx" --results-directory testing/qa-audit-20261202
```

[Fresh TRX](qa-regression.trx): **25 total, 21 passed, 0 failed, 4 skipped**. [Console output](tests.txt).

- 18 passing AV Operator cases test rule/read-model behavior, including three theory rows. They use constructed records and in-memory sources, except for the real unavailable adapter. They do not authenticate a device, upload bytes or hash a transferred file.
- One layout test checks path strings. One service test exercises an actual disposable SQLite database and a successful directory move; its seed hash is not a verified checksum and it does not cover protected states, containment or crash recovery.
- One passing template test has an empty body and establishes nothing.
- Four skipped empty integration scenarios: Cloud upload/independent verification; offline LAN interruption/retry; provisional reconciliation; durable attributed history after restart. They are blockers, not coverage successes.
- No existing xUnit case drives WPF. This audit's separate native scripts drive actual controls; raw interaction assertions are not an operational end-to-end suite.
- No line/branch coverage percentage was collected; passing count is not a coverage percentage.

Critical uncovered areas: real auth/revocation/offline grants, validation/malware limits, transfer byte integrity, idempotency, retry/reconciliation, actual protected-file handles, live playback, clock behavior, crash/power-loss recovery, two-hall/device concurrency, manifest/override conflict handling, recovery restore and production deployment security.

## 7. Evidence quality and untested limits

- Initial Inventory harness had PowerShell variable-shadowing and startup-handle mistakes; [initial harness errors](Inventory-harness-error.json) are retained and are not application bugs. Corrected inventory opened/captured all 16 routes and five tabs.
- All-results D07/A04/A05 failed because of rebuild timing and duplicate UIA item peers lacking SelectionItem. Follow-up T01/F01/F02 exercised the actual controls successfully. Initial failures do not imply broken timer-button or route/filter widgets.
- File-picker UIA exposes shell content but not every common-dialog control. Native IDCANCEL/Open was used to confirm existing-file selection and cancellation. Missing-file probing left an ambiguously identified warning/dialog; it is **BLOCKED / inconclusive**, not an accepted negative-file test or a confirmed application defect. Both failed attempts are retained. Current scripts are audit trails, not a clean unattended CI suite.
- Synthetic UIA invocations can reach underlying WPF controls while a common dialog is open. Such invocations are not equivalent to a human click. Their downstream assertions are not accepted as proof of modal usability. QA closed only its own modal windows before controlled restart.
- Early screen-copy images after the first picker invocation may show the foreground dialog rather than the app. In particular `operator-480.png` is rejected as app evidence. Use PrintWindow `verified-narrow.png` for the narrow-layout finding. `*-uia.json` records can include owned dialogs; do not treat every descendant as a page control.
- File permission-denied/locked files, populated long speaker names, large lists, full keyboard/focus/hover coverage, all grid affordances, Hall C selection and every scrollbar button remain unverified. No unsupported state was injected into production WPF just to manufacture populated UI results.
- No network cable/firewall/service disruption, disk exhaustion, process kill during a real move, real device commands, remote control, production credential use, or real playback was attempted.
- This audit is comprehensive discovery with bounded execution, **not complete acceptance of every requested workflow**. Operational gaps and automation limits prevent that claim.

## 8. UAT and production gates

**Ready for limited prototype UAT:** navigation, shell responsiveness, collapse/expand, native layout inspection, demo overlay behavior, unavailable-state wording, disabled dispatch, and narrowly scoped file selection. Bugs QA-008/009 need to be acknowledged during that review. User observations must still be recorded separately.

**Not ready for operational UAT:** speaker intake, event preparation, authenticated multi-hall delivery, podium operation, media-server supervision, live safety, offline continuity or disaster recovery. None has an available end-to-end implementation here.

Before production use, a separately authorized development plan must address the High service/safety defects, implement the missing identity/contracts and durable transfer foundation, enforce actual file protection, then demonstrate one real isolated Cloud-to-podium and offline-LAN vertical slice with device receipts. Follow with playback/readiness/recovery and two-hall failure-injection acceptance. Do not expose existing package/move services as production workflows before safety/containment/integrity fixes and regression tests.

The QA audit does not authorize those fixes. DEC-003 remains active. No commit, push, deployment or feature implementation was performed by this audit.
