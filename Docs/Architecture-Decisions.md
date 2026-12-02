# Technite AV System architecture decision register

Recorded: 2026-12-02. Authority: explicit project-owner approval in the Phase 0 Decision Update.

These decisions supersede conflicting recommendations in earlier documents. Approval of a design is not evidence of implementation. Existing source, migrations and databases remain unchanged.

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

Status: **Approved; active now.**

- Record DEC-001 and DEC-002 as approved design decisions.
- Do not implement these decisions yet.
- Do not change source code, schemas, migrations, APIs or WPF screens.
- Do not resume feature development until manual testing is completed **and** the project owner explicitly authorizes resumption.

Current permitted activity: inspect existing behavior and prepare/maintain architecture and manual-testing documentation. This update does not authorize new integration, migration execution, transfer enablement, fixes, dependency changes or feature development.

Manual testing uses the [current-functionality checklist](Manual-Testing-Checklist.md). A reported defect is evidence for review, not permission to fix it. Test completion alone does not lift the hold.

## Remaining contract work — not newly approved

The previous Phase 0 proposals remain proposals except where DEC-001/002 explicitly settle them. Outstanding details include company identity/device enrollment, authenticated assignments, stable Technite talk/session mappings, Cloud/LAN wire contracts, offline grants, validation limits, Auto fallback, durable transfer/audit persistence, reconciliation and multi-day folder placement. None may be implemented during DEC-003.

## Related evidence

- [Architecture reference](Database-and-Architecture.md)
- [AV Operator increment assessment](AV-Operator-Module.md)
- [Existing verification record](../testing/av-operator/README.md) — historical test evidence, not current manual sign-off
