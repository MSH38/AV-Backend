# Technite AV System architecture decision register

Recorded: 2026-12-02. Authority: explicit project-owner approval in the Phase 0 Decision Update.

Updated: 2026-12-10. DEC-004 records the project owner's explicit Media Server / Podium architectural correction. It supersedes conflicting timer-authority statements in earlier specifications.

These decisions supersede conflicting recommendations in earlier documents. Approval of a design is not evidence of implementation. Existing source, migrations and databases remain unchanged.

## Canonical 2026-12-20 update

The active target is defined in [Architecture-Canonical-2026-12-20.md](Architecture-Canonical-2026-12-20.md), [ERD-and-Data-Dictionary.md](ERD-and-Data-Dictionary.md), and [Change-Summary-2026-12-20.md](Change-Summary-2026-12-20.md). Historical entries below remain preserved. Speaker-only presentation ownership, newest-upload-always-default, old folder examples, and unqualified production API/transfer claims are superseded. Talk IDs, halls, immutable versions, explicit defaults, LAN transfer requirements, and open decisions are consolidated in the canonical documents.

## DEC-001 — Backend Ownership

Status: **Approved design; implementation on hold under DEC-003.**

- Laravel owns the AV Cloud API and PostgreSQL production schema/migrations.
- .NET owns the native WPF desktop application and local SQLite persistence/migrations.
- Avoid dual ownership of PostgreSQL migrations.
- Do not modify existing migrations or databases.

Implication: existing EF Core PostgreSQL entities and migrations are historical prototype/reference material, not authorization to manage the production PostgreSQL schema. Do not remove, rewrite, apply or transfer them under this decision. Any future transition requires a separately authorized, non-destructive plan and deployment inventory.

Supersedes: older ASP.NET Core cloud recommendations, unqualified EF Core migration ownership, and statements that Laravel ownership remains undecided. No new choice between Laravel and ASP.NET Core is required.

## DEC-002 — Presentation Cardinality

Status: **Approved design; implementation on hold under DEC-003.**

- One Talk can have zero or more logical Presentations.
- Each logical Presentation belongs to one Talk initially.
- Each Presentation can have multiple immutable Versions.
- Selecting a default version must be explicit.
- New uploads must never automatically replace a prepared, open, or live presentation.

Implication: future contracts must distinguish Talk, Presentation and Version identity. A speaker, filename or agenda snapshot row must not substitute for the stable talk identity. Cross-talk sharing is not implicitly approved.

Current gap: cloud presentations still relate to event speakers without an explicit talk relationship. Local and AV Operator models do not implement the approved cardinality end to end. Do not change them during the hold. Existing protections for viewed files also remain requirements; this decision does not weaken them.

## DEC-003 — Implementation Hold

Status: **Approved historical hold; unrelated development remains on hold.** Later explicit user instructions authorize scoped Timers & Cues work; see DEC-004. The original terms below are retained as the historical decision, not as a request to reapprove already authorized timer work.

- Record DEC-001 and DEC-002 as approved design decisions.
- Do not implement these decisions yet.
- Do not change source code, schemas, migrations, APIs or WPF screens.
- Do not resume feature development until manual testing is completed **and** the project owner explicitly authorizes resumption.

Current permitted activity: inspect existing behavior and prepare/maintain architecture and manual-testing documentation. This update does not authorize new integration, migration execution, transfer enablement, fixes, dependency changes or feature development.

Manual testing uses the [current-functionality checklist](Manual-Testing-Checklist.md). A reported defect is evidence for review, not permission to fix it. Test completion alone does not lift the hold.

## DEC-004 — Media Server operational authority and Podium independence

Status: **Approved architectural correction, 2026-12-10.** Authority: the project owner's explicit "Approved Architectural Clarification — Media Server and Podium Responsibilities" instruction.

### Media Server authority

- The Media Server running the AV Operator application is the central controller and single authoritative source of operational timer state.
- Preserve the existing Media Server local timer as the basis of control. Do not create a competing authoritative Podium timer session.
- The Media Server owns duration, start/pause/resume/reset, add/subtract time, warning/critical thresholds, flashing, alarms and acknowledgment, visibility, and selected output routing.
- Central event, agenda, speaker, presentation and synchronization management, device supervision, live control, and authorized Podium monitoring/intervention are Media Server responsibilities. This does not change DEC-001's Laravel/PostgreSQL ownership.
- Remote viewing, keyboard/mouse control and presentation intervention are architectural responsibilities, not claims of existing functionality or authorization to implement unrelated remote-control features in the timer increment.

### Podium independence

- A physically present Podium operator must remain able to open PowerPoint/PDF/video files, browse event folders, start/end presentations, change slides, and use the local keyboard/mouse normally.
- Routine presentation operation must not depend on per-action Media Server intervention.
- A Podium timer receiver renders Media Server state on assigned displays. It may interpolate remaining time between messages, but must reconcile to Media Server state; interpolation is not independent timer authority.

### Display routing and presentation isolation

- Supported output destinations are the operator preview, directly attached monitors/projectors/dedicated timer displays, Podium presenter displays, and other explicitly assigned remote displays; multiple selected outputs may render simultaneously.
- Enumerate real physical displays and let the operator assign logical roles manually. Windows display numbers do not establish presenter/audience roles. Logical identities remain distinct from physical mappings.
- Audience presentation, presenter timer and Podium operator desktop are independent outputs. Timer rendering must not replace, minimize, close, interrupt or steal focus from the active presentation.
- Render only on explicitly assigned physical displays. Do not silently fall back to an unassigned output when a target disconnects.
- Display enumeration alone does not establish audience/OBS isolation or prove remote rendering. Connection, receipt, rendering and physical display verification must remain distinguishable.

Supersedes: the earlier technical specification's requirement that the Podium own authoritative timer state. Podium persistence or cached snapshots, if later implemented, must not transfer authority away from the Media Server.

### Continued isolation, communication and audio requirements

- A disconnected or changed assigned display must be reported, never replaced automatically by another display. Local presentation operation must remain unaffected.
- LAN communication retains mutually authenticated WebSockets, identified devices, acknowledgments, state versions, heartbeat/connection monitoring, reconnection and rejection of duplicate/outdated state.
- During a connection failure the Media Server remains authoritative; the receiver may estimate the last received state, visibly marked stale. Reconnection reconciles rather than restarts the timer.
- Remote assistance is future work requiring authentication, authorization, visible session indicators, local termination and audit logging. It must not lock/log out the local operator. No remote input endpoints are authorized by this timer increment.
- Recorded/custom alarm audio, volume, preview and stop controls remain local to the Media Server. Podium receivers and presenter outputs are visual only.

Implementation status (2026-12-13): scoped timer delivery now includes explicit local physical-display routing, a visual-only Podium receiver, pinned-certificate mutual TLS WebSockets, versioned snapshots/acknowledgments, stale estimation and reconnect reconciliation. Trust and routing choices are session-only; local device identities persist in the current-user certificate store. Remote desktop/input, durable enrollment/auditing and actual two-PC/display isolation verification are not implemented or proven. See the [timer output verification record](../testing/timer-outputs/README.md). Unrelated development, schemas and production migrations remain outside scope.

### Scoped D1 authorization - 2026-12-16

The project owner explicitly authorized Device Management D1: LAN discovery, manual IP fallback, stable certificate identity/name, Media Server/Podium roles, local secure approval, persistent trust, presence, multiple Podiums, reconnect and revocation. OBS Phases 1-3 remain preserved. This is not authorization for remote screen/input, presentation transfers, cloud/schema work or unrelated modules. D1 management trust persists; timer channels and physical display assignments still require their existing explicit setup. See [D1 implementation and hardware limits](Devices-D1.md).

### Scoped D2 authorization - 2026-12-16

The owner authorized D2 device health monitoring over the existing authenticated D1 connection: real host/device identity, endpoint/role, latency/last seen, CPU/RAM, local disk availability, display resolutions, application version, PowerPoint process presence and freshness. No simulated health, remote viewing/input, presentation transfer or new operational authority is approved. See [D2 measurements, verification and hardware limits](Devices-D2.md).

### Scoped D3 authorization - 2026-12-16

The owner authorized on-demand remote screen viewing from Media Server to paired Podiums, with separate local screen consent, physical-monitor selection, local termination, independent media transport, resource limits and freshness/recovery indicators. This does not authorize remote keyboard/mouse input, file transfers, another Windows session, presentation interruption or OBS production control. Screen consent is session-only and does not follow automatically from pairing. See [D3 transport, verification and hardware limits](Devices-D3.md).

## Remaining contract work — not newly approved

The previous Phase 0 proposals remain proposals except where DEC-001/002 explicitly settle them. Outstanding details include company identity/device enrollment, authenticated assignments, stable Technite talk/session mappings, Cloud/LAN wire contracts, offline grants, validation limits, Auto fallback, durable transfer/audit persistence, reconciliation and multi-day folder placement. None may be implemented during DEC-003.

## Related evidence

- [Architecture reference](Database-and-Architecture.md)
- [AV Operator increment assessment](AV-Operator-Module.md)
- [Existing verification record](../testing/av-operator/README.md) — historical test evidence, not current manual sign-off
