# Confirmed defect register

All findings: 2026-12-02, existing implementation unchanged. Common environment: Windows NT 10.0.26300.0; .NET 8 application built with SDK 11.0.100; loaded Desktop DLL hash `AA3D01C2E6B48025ADE1539778781800E797EF79A0285073E205ED01A86B883A`. See [build identity](build-identity.json) and [report limitations](QA-Report.md#7-evidence-quality-and-untested-limits).

Service findings are reproducible with [QA-only caller](ServiceProbes/Program.cs) through `dotnet run --project testing/qa-audit-20261202/ServiceProbes/ServiceProbes.csproj --no-restore`. It allocates new temp fixtures and retains them; it never uses an existing event database. Restoring that QA project requires only the already cached project dependencies; see [local-source restore output](probe-restore.txt). Do not substitute a real package or database. Current report state: **Open, not fixed** for every finding. Missing features are listed separately in the report.

## QA-001 — Prepared presentation folder can move

- Severity: **High**. Module: local package / doctor move service; no desktop route connected.
- Preconditions: new SQLite fixture with a speaker folder and version whose State is Prepared; file exists. No real presentation application is involved.
- Steps: seed MOVE01; call the existing MoveAsync for Day 2 -> Day 1.
- Expected: reject/defer any move affecting a protected presentation and preserve its operational path until safe/authorized.
- Actual: directory moves, version remains Prepared, and version path changes. IDs and fixture bytes are preserved, but there is no protected-state gate.
- Evidence: [MOVE01](service-probes-final.json), [implementation](../../src/AVSystem.Infrastructure/Persistence/Local/DoctorFolderMoveService.cs).
- Reproducibility: reproduced in two independent temporary fixture runs. Scope: service-level Prepared metadata, not a demonstrated live file-handle failure.
- Requirement: PRD FR-010 / technical specification presentation safety; preserve open/prepared/viewed/live files.

## QA-002 — Stored relative source path escapes package root

- Severity: **High**. Module: local package / doctor move service.
- Preconditions: QA package inside a unique temp root; stored RelativePath is `../qa-owned-sibling`; the sibling contains only newly created QA bytes.
- Steps: seed MOVE03; invoke MoveAsync to Day 1 using the package root.
- Expected: resolve/canonicalize source and target, enforce containment, reject traversal before moving anything.
- Actual: sibling outside the package root is moved into the package. The probe's outer safety guard keeps both paths inside the QA fixture root.
- Evidence: [MOVE03](service-probes-final.json), [unchecked path combination](../../src/AVSystem.Infrastructure/Persistence/Local/DoctorFolderMoveService.cs).
- Reproducibility: two isolated runs. No real user folder was moved. Reachability through desktop/API is not established because the service is not connected there.
- Requirement: event-package isolation, no unrelated-event/file operations, trustworthy local file paths.

## QA-003 — Default version can belong to another presentation

- Severity: **High**. Module: local SQLite model; presentation selection integrity.
- Preconditions: two logical presentations and versions in a new fixture DB.
- Steps: DB03 assigns presentation A.DefaultVersionId to presentation B's version; SaveChangesAsync.
- Expected: invariant rejects a default not owned by its logical presentation.
- Actual: SQLite accepts and persists the assignment. The FK verifies existence only, not same-presentation ownership.
- Evidence: [DB03 IDs](service-probes-final.json), [default FK configuration](../../src/AVSystem.Infrastructure/Persistence/Local/LocalDbContext.cs).
- Reproducibility: two isolated runs. No production presentation selection was changed. Cloud model has a similar source-level configuration, but PostgreSQL behavior was not tested.
- Requirement: DEC-002 and stable presentation/version selection; prevent wrong-talk/version selection.

## QA-004 — Distinct events with same name/year collide

- Severity: **Medium**. Module: local event-package service.
- Preconditions: new packages root, two different external event IDs with identical title/year.
- Steps: DB01 creates event-A, then creates event-B with the same title/year under that root.
- Expected: separate identity-safe packages, or an explicit controlled collision outcome without pretending to create/open event-B.
- Actual: both resolve to the same SQLite path; second insert throws `UNIQUE constraint failed: Events.PackageName`. Only event-A remains. No overwrite of event-A was observed.
- Evidence: [DB01](service-probes-final.json), [path generation](../../src/AVSystem.Infrastructure/Persistence/Local/EventPackageLayout.cs), [creation](../../src/AVSystem.Infrastructure/Persistence/Local/EventPackageService.cs).
- Reproducibility: two isolated runs, first retaining a full stack trace in [initial output](service-probes.txt).
- Requirement: PRD FR-001; event identity must not be the title/folder name; independent event-package isolation.

## QA-005 — Folder day and local agenda day diverge after move

- Severity: **Medium**. Module: doctor move / local agenda consistency.
- Preconditions: linked LocalAgendaItem and LocalSpeakerFolder both Day 2 in MOVE01.
- Steps: call MoveAsync to Day 1; inspect linked rows.
- Expected: coordinated accepted placement update leaves operational local agenda/day references consistent, without rewriting official snapshot history.
- Actual: folder DayNumber becomes 1 while linked agenda DayNumber remains 2. The service has no surrounding agenda coordinator in the current application.
- Evidence: [MOVE01 folderDay/agendaDay](service-probes-final.json), [move service](../../src/AVSystem.Infrastructure/Persistence/Local/DoctorFolderMoveService.cs).
- Reproducibility: two isolated runs. Scope: service postcondition, not an executed official agenda synchronization.
- Requirement: architecture day-movement SQLite consistency and PRD FR-025 separation of official agenda and local operation.

## QA-006 — Negative target day accepted

- Severity: **Low**. Module: doctor move input validation.
- Preconditions: valid Day 2 fixture.
- Steps: MOVE02 calls MoveAsync with newDayNumber = -1.
- Expected: invalid day rejected before filesystem/database mutation.
- Actual: creates/moves into `Days/Day--01/...`; folder and version paths use the invalid day.
- Evidence: [MOVE02](service-probes-final.json), [day formatting](../../src/AVSystem.Infrastructure/Persistence/Local/EventPackageLayout.cs).
- Reproducibility: two isolated runs. User-facing reachability is currently absent.
- Requirement: valid day-based event package structure and input validation.

## QA-007 — Package creation marks a synchronization timestamp without sync

- Severity: **Medium**. Module: local package metadata.
- Preconditions: empty new packages root; no network/provider/file download.
- Steps: DB01 creates the first package; read LastSynchronizedAtUtc.
- Expected: unknown/not-synchronized state until successful synchronization; creation time must not stand in for successful sync.
- Actual: service sets LastSynchronizedAtUtc to current UTC during initial row creation.
- Evidence: [DB01 newestSyncTimestamp and actualSynchronizationPerformed=false](service-probes-final.json), [creation service](../../src/AVSystem.Infrastructure/Persistence/Local/EventPackageService.cs).
- Reproducibility: two isolated runs. Current Overview does not read this field, so no claim of a persisted UI misreport from this field is made.
- Requirement: truthful synchronization/readiness evidence; PRD FR-026 and checksum-before-ready reliability requirements.

## QA-008 — Minimum-width AV Operator navbar overlaps

- Severity: **Medium**. Module/screen: shared navbar on AV Operator.
- Preconditions: native WPF, unavailable module, client width 480 at 96 DPI (supported by window minimum).
- Steps: open AV Operator; reduce outer window to 496 x 539 at 96 DPI; inspect the navbar.
- Expected: breadcrumb and unauthenticated-service message remain readable without overlap; all controls can be reached by layout/scroll.
- Actual: `Workspace > AV...` collides with `Not authenticated · Services unavailable`.
- Evidence: [accepted window capture](verified-narrow.png), [capture metadata](verified-narrow-capture.json), [fixed operator navbar layout](../../src/AVSystem.Desktop/LovableShell.cs).
- Reproducibility: observed in repeated narrow captures. Do not use `operator-480.png`, which was contaminated by a foreground file dialog.
- Requirement: manual checklist M06 / supported-window usability. This is not a claim of a Lovable pixel-comparison failure.

## QA-009 — Unavailable module claims synchronized offline presentations

- Severity: **High** for misleading operational availability. Module: AV Operator + shared offline banner.
- Preconditions: default unavailable provider, no authenticated operator/assignments, no synchronized event package.
- Steps: open Overview; click Online to switch the demo state to Offline; navigate to AV Operator.
- Expected: unavailable/unknown operational state; no assertion that presentations exist or transfers are queued.
- Actual: shared banner claims synchronized presentations remain available (and its full source text says transfers are queued) above the module's explicit unavailable-service warning. Demo state leaks into an otherwise fail-closed module.
- Evidence: [native narrow capture](verified-narrow.png), [native UI text](verified-narrow-uia.json), [global offline banner](../../src/AVSystem.Desktop/LovableShell.cs).
- Reproducibility: native navigation reproduced it; source makes it deterministic while the in-memory flag is false. No actual queued transfer was found.
- Requirement: unavailable is not Ready/Healthy; manual M17-M24 and AV Operator failure/availability contracts. Intentional Overview demonstrations do not justify unsupported availability claims inside this module.

## QA-010 — Successful folder move has no business audit record

- Severity: **Medium**. Module: doctor move/audit persistence.
- Preconditions: new fixture with empty AuditEvents and a valid folder/version.
- Steps: MOVE01 performs the successful move; query AuditEvents.
- Expected: attributed move record or transactional outbox/audit intent alongside the operational change.
- Actual: auditCount remains zero; no audit writer is called by the service.
- Evidence: [MOVE01 auditCount](service-probes-final.json), [move service](../../src/AVSystem.Infrastructure/Persistence/Local/DoctorFolderMoveService.cs).
- Reproducibility: two isolated runs. No UI audit/history capability is claimed; those remain separate missing features.
- Requirement: architecture moving-doctor step 7 and PRD FR-028.
