# Documentation and Architecture Change Summary — 2026-12-20

## Documents added or updated

Added canonical architecture, system goals, ERD/data dictionary, API integration requirements, roadmap, readiness checklist, and implementation status. Existing architecture/ADR, AV Operator, device, OBS, and acceptance records remain preserved as historical and implementation evidence.

## Main changes

- Presentation ownership is Talk ID-based with many-to-many Talk/Speaker support.
- Multiple halls and explicit event/hall device assignments are first-class.
- Default, eligible, latest-uploaded, and currently-open/live versions are distinct.
- Canonical operator folders now use `Event/Agenda/Day/Hall/Speaker/Talk ID - Talk Name` and immutable ID/hash rules.
- LAN synchronization is Phase 1, with protocol and scanner fallback explicitly open.
- DEC-004 timer authority and OBS production boundaries are preserved.
- Readiness is split into scoped blockers and warnings.
- .NET 8/Laravel-undelivered current state is separated from the .NET 10/Laravel 13 target.
- Existing D1–D4, timers, OBS, demo, and local persistence work is preserved while hardware/API/production claims remain bounded.

## Superseded or unresolved decisions

Superseded rules include speaker-only presentation assignment, newest-upload-always-default, speaker-only folder examples, and any claim that real website APIs, antivirus, production transfer, or final backend authentication are implemented. Open decisions remain API contract, scanner/fallback, offline authorization, LAN protocol, performance thresholds, hardware compatibility, Laravel responsibility, deployment recovery, and WPF/web-first/hybrid selection.

## Recommended next milestone

Obtain and approve the website API contract with stable Event/Speaker/Talk/Hall/Session IDs, then agree the Phase 1 validation/scan and authenticated synchronization contracts before implementing dependent features. This is a recommendation, not authorization to modify code or migrations.
