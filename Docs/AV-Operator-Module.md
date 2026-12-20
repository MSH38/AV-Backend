# AV Operator module assessment and contracts

## Canonical 2026-12-20 update

The active product and architecture requirements are [Technite-Audiovisual-System-PRD.md](Technite-Audiovisual-System-PRD.md), [Architecture-Canonical-2026-12-20.md](Architecture-Canonical-2026-12-20.md), [ERD-and-Data-Dictionary.md](ERD-and-Data-Dictionary.md), and [API-Integration-Requirements.md](API-Integration-Requirements.md). This assessment remains implementation evidence and does not authorize code or schema changes.

## Scope and implementation assessment

The AV Operator workstation prepares and delivers presentations for assigned talks and podiums. It does not acquire live-control privileges by virtue of its role. The approved configuration supports one workstation serving several halls and several workstations with separate or overlapping authorized assignments.

Reusable foundations are the [presentation entities](../src/AVSystem.Core/Domain/CloudEntities.cs), [local package model](../src/AVSystem.Core/Domain/LocalEntities.cs), [package service](../src/AVSystem.Infrastructure/Persistence/Local/EventPackageService.cs), [folder move service](../src/AVSystem.Infrastructure/Persistence/Local/DoctorFolderMoveService.cs), existing shell navigation, native controls and embedded branding. These services are not recreated or wired to new workflows prematurely.

The current schema has no explicit presentation-to-talk link, scoped multi-hall device/operator assignments, device verification evidence or durable transfer/reconciliation workflow. A unique event/speaker folder currently prevents representing independent day placements for one doctor. Existing tests exercise path generation and a successful move, not actual file transfer. No API client, identity adapter, R2 upload or LAN receiver exists.

This increment adds transport-independent read models, scoped policy checks, filtering, a provider interface, a fail-closed unavailable provider and five WPF screen structures. It changes no EF entity, database, migration, folder or authoritative presentation record. Test fixtures belong only in tests. The existing Overview demonstration remains unchanged and is not a data provider for this module.

## Requirement authority

Update 2026-12-02: the [approved decision register](Architecture-Decisions.md) supersedes earlier unresolved ownership/cardinality proposals. DEC-001 approves Laravel ownership of the AV Cloud API and PostgreSQL production schema/migrations, with .NET owning WPF and local SQLite. DEC-002 approves zero or more logical presentations per talk, one talk per presentation initially, immutable versions and explicit default selection. These relationships are not yet implemented. DEC-003 holds all implementation until manual testing is complete and the owner explicitly authorizes resumption; use the [manual checklist](Manual-Testing-Checklist.md).

The latest AV Operator request approves hybrid assignments, both Cloud and Direct LAN delivery, Auto/Cloud/Direct LAN selection, talk-specific presentation status, multiple talks/days per speaker, per-podium verification, immutable versions, no automatic selected-version replacement, and company-managed identity without shared desktop secrets.

The [PRD](Technite-Audiovisual-System-PRD.md), [canonical architecture](Architecture-Canonical-2026-12-20.md), and [API requirements](API-Integration-Requirements.md) remain subject to the approved decision register. Earlier reconciliation proposals not settled by DEC-001/002 remain unresolved. PostgreSQL, SQLite, R2 and native WPF responsibilities are preserved. Design approval does not authorize modifying existing migrations or databases.

## Scoped authorization

An assignment is an exact operator, source workstation, event and hall tuple with explicit capabilities. An operator may hold many assignments. Source workstations are not permanently bound to one hall. Target podium event/hall scope must match the selected talk. Missing identity, assignment, capability or target evidence denies the operation. UI filtering is defense in depth, not a replacement for server and receiver authorization.

The module capability vocabulary covers viewing assigned work, upload, transfer initiation, explicit default selection, history, assignment management and administration. It grants no presentation start/stop, live replacement, immutable-history deletion or unrelated hall access. Administration does not implicitly grant other capabilities. Exact company claims and offline lease validation remain adapter contracts.

## Talk and version identity

Rows identify event and talk, not speaker or filename. A read-model row carries one assigned target; independent target observations can produce multiple rows for the same talk. Day, hall, session and speaker remain talk dimensions; one speaker can occur in many rows on different days. Talk IDs and mapping to Technite agenda items require API-team agreement. The initial types are in-process read models, not wire DTOs or EF entities.

An immutable version reference distinguishes authoritative and provisional identity. No version or upload mutates the selected version. Verification is specific to the selected version, expected SHA-256/size and target device. A Verified flag with a wrong version, checksum, size or reporting device cannot establish verified availability. Unknown/missing selected-version information remains Unknown. File presence and verified bytes do not establish playback readiness. Stale or offline device communication remains separate from stored file verification evidence.

## Cloud upload lifecycle

Proposed contract: authorize scope and talk, initiate an upload attempt, upload to authorized staging, validate format/size/content/checksum/malware, finalize an immutable version idempotently, publish version metadata, then synchronize each authorized podium independently. Cloud acceptance does not mean podium availability. Local file selection does not start an upload. The target must confirm exact-version verification before a delivery can be presented as verified. File limits, supported codecs, scanner and upload/finalization endpoints remain unapproved.

## Direct LAN transfer and Auto routing

Approved requirements: authenticate both devices, authorize event/hall/talk scope, stage immutable bytes, resume or safely retry, verify on the target, retain durable history and never replace open/prepared/live files. No network listener or transfer protocol is implemented in this increment.

Proposed protocol fields: transfer/attempt IDs, operator/source/target IDs, event/talk/presentation/version references, expected size/SHA-256, authorization proof, progress checkpoint, target outcome and correlation ID. Receiver acknowledgments must distinguish bytes received from bytes verified and selected/playback readiness. Retry must remain idempotent for an attempt; a genuine new upload may create a new immutable version even with the same filename. No success is inferred from socket completion.

Auto routing policy is unresolved. Auto must never bypass scope checks, silently create a second logical upload, or report target success from cloud acceptance. The route choice control is available, but execution remains unavailable until an authorized adapter and approved routing policy exist.

## Provisional identity and reconciliation

An offline LAN transfer requires a unique provisional version/transfer identity and durable actor/device/talk/checksum history before sending. A future reconciliation service must map that identity to an authoritative version idempotently while retaining original identity and attribution. Equal checksums alone do not prove equal business uploads. Preserve conflicting selections and versions for explicit resolution; do not overwrite or silently merge history. Identifier allocation, server mapping, offline grants and duplicate/conflict rules require approval before persistence or transport is implemented.

## UI screen contracts

| Screen | Input and read model | Safe initial behavior |
|---|---|---|
| Event and Hall Selection | Authorized operator/workstation context, event, day, multiple halls and target podiums | No inferred identity or assignments; unavailable provider leaves selectors empty and explains why |
| Presentation Dashboard | One row per talk and assigned target; event/day/hall/session/speaker/title/time, upload, selected version, target verification, uploader/time and last device update | Search and filter approved read-model rows; no production fixtures or inferred zero missing files |
| Upload and Transfer | Selected talk, authorized target, local file and route | File picker and route selection only; transfer stays disabled without backend/identity/transport contracts |
| Podium Readiness | Target, assigned hall, connectivity, timestamps and required/verified/missing/failed file counts | Empty/unavailable is not Healthy or Ready; playback readiness remains distinct |
| Upload and Transfer History | Durable operator/source/talk/version/attempt/method/target/outcome/retry/reconciliation records | No fabricated activity; diagnostics are not used as business audit history |

View filters include speaker/title search, event/day/hall, missing upload, uploaded but not verified, verified file availability and failures. Scope filtering precedes display filters. A matching checksum from another podium never satisfies a row. Empty verified results do not imply the event has no missing talks when the service is unavailable. Required/verified aggregate counts, upcoming-talk warning thresholds, active target selection and actionable retries remain deferred until complete assignment/manifest and transfer contracts exist. The initial transfer screen shows the target from the selected assigned row without inventing an enrollment list. Shared shell context and demo badges are suppressed on this module only; other pages are unchanged.

## Failure and safety contracts

No folder creation or movement is added: multi-day placement and active-file safety are blockers. No schema or migration is changed. Transfer initiation requires identity/authorization checks at both endpoints and cancellation/retry/error semantics. Lost acknowledgments produce an unknown/reconcile state, not automatic success. Stale timestamps, unavailable providers, authorization denial, validation rejection, checksum mismatch, disk full, interrupted transfer and reconciliation conflict must remain distinguishable.

## Required schema work after approval

- Explicit talk-to-presentation mapping; stable session/day/hall identifiers and timezone mapping.
- Event/hall/operator/source-device assignments and authorized target device relationships.
- Upload attempts, immutable version references, per-target verification and playback-readiness evidence.
- Durable transfer attempts/checkpoints, provisional mappings, audit attribution and idempotent delivery acknowledgment.
- Doctor/day placement model compatible with repeated appearances, without destructive replacement of existing paths.

## Acceptance matrix

| Scenario | Initial rule coverage | Deferred operational acceptance |
|---|---|---|
| 1 One workstation and multiple authorized halls | Scoped filtering/policy tests | Real identity/device enrollment |
| 2 Two workstations assigned separately | Cross-operator/device/hall denial tests | Receiver and server enforcement |
| 3 Multiple talks per speaker | Talk-keyed filtering tests | Authoritative agenda mapping |
| 4 Speaker on multiple days | Day-specific read-model tests | Folder placement and move contract |
| 5 Same filename and multiple versions | Version selection is explicit; references remain distinct | Real upload/version persistence |
| 6 Missing presentations | Missing filter tests | Authoritative complete talk manifest |
| 7 Cloud then independent verification | Per-target/version/hash/size evidence tests | R2, signed download and receiver integration |
| 8 LAN without cloud | Unavailable adapter denies execution | Secure LAN protocol and offline lease |
| 9 Reconnect reconciliation | Provisional identity represented, not merged | Durable mapping and conflict service |
| 10 Interruption and retry | Execution unavailable; cannot report fabricated progress | Checkpoint/retry/acknowledgment tests |
| 11 New upload while old version live | Read model does not auto-select latest | Protected-file and playback adapters |
| 12 Unauthorized cross-hall transfer | Scoped policy tests | Authenticated endpoint integration |
| 13 Stale/offline podium | Communication state remains explicit and separate | Heartbeat/clock policy and real observations |
| 14 Attributed history after restart | Typed history read model, empty unavailable state | Transactional audit persistence/restart test |

Passing rule tests is not acceptance of the deferred transport, persistence or security integrations.

## Blocking decisions and next increment

Approve the talk/agenda identity mapping, authenticated assignment source, target enrollment/offline grants, Cloud API lifecycle, secure LAN protocol, Auto route policy, provisional reconciliation, file limits and multi-day placement/active-file rules before their dependent implementation. No passwords, speculative endpoints or insecure shortcuts are substitutes.

After manual testing and explicit authorization to resume, the proposed next increment is one approved assignment/talk provider, followed by a durable transfer journal and one authenticated receiver route with failure-injection tests. This is a dependency recommendation, not authorization to start. Functional authorization, immutable files and actual podium verification precede visual polish.
