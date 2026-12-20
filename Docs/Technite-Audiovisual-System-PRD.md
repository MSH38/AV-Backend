# Technite AV System — Product Requirements Document

**Revision:** 2026-12-20
**Status:** approved direction with TBD thresholds; documentation only

## Vision and problem

Technite AV System reduces conference setup effort and operational risk by coordinating presentations, agenda data, halls, Podium devices, timers, monitoring, and recovery around the existing PowerPoint and OBS workflows. It must remain useful when internet connectivity is interrupted.

## Users and devices

| Role/device | Responsibilities |
|---|---|
| AV preparation operator | Import, review, validate, assign, synchronize, and recover presentations across halls |
| Media Server operator | Operate one hall's authoritative timer and Live Control; monitor assigned Podiums |
| Podium operator | Independently operate PowerPoint locally and receive timer state |
| Speaker | Select an authorized talk and upload/review presentation versions |
| Administrator | Manage authorized users/devices and audit access |
| AV Preparation Laptop | Multi-hall preparation and synchronization |
| Media Server Laptop | Local control center for a hall |
| Podium Laptop | Assigned-hall presentation operation and timer display |

## Functional requirements

1. Integrate events, halls, sessions, talks, and speakers using stable external IDs once the website contract is supplied.
2. Associate presentation records with Talk ID. Support multiple talks per speaker and multiple speakers per talk.
3. Preserve immutable versions, SHA-256, validation/scan evidence, explicit default selection, and active/open-file safety.
4. Use the canonical `Event/Agenda/Day/Hall/Speaker/Talk ID - Talk Name` folder layout with stable IDs underneath.
5. Import USB files through the AV Laptop, submit them for server-side validation/scanning, and distribute only successfully scanned files. Macros are disabled by default.
6. Synchronize late uploads continuously when online and distribute verified files over authenticated LAN when internet is unavailable but LAN remains available.
7. Make the Media Server the sole timer authority for each hall. Podium operation remains independent of timer connectivity.
8. Classify readiness as scoped blockers and warnings; a missing future presentation does not block an entire session.
9. Provide logs, audit attribution, backup, recovery, interrupted-transfer recovery, and reconciliation after reconnect.
10. Open PowerPoint Desktop manually in Phase 1. Preserve native fonts, video, animations, transitions, and Presenter View.
11. Keep OBS as the production controller. AV monitoring is read-only unless a separately approved capability says otherwise.

## Non-functional requirements

The product must measure timer command latency/synchronization, responsiveness, file synchronization speed, CPU/RAM/network use, monitoring, remote viewing/control latency, startup, reconnection, and recovery. Final numerical thresholds are **TBD** and must be based on actual benchmarks, load tests, and multiple office-based multi-device conference simulations. Existing same-PC/static/co-hosted evidence must retain its conditions and cannot be presented as conference benchmarks.

Security requires authenticated devices, explicit event/hall/talk authorization, visible remote-assistance consent/status, local cancellation, append-only audit, bounded offline authorization, revocation handling, and no unlimited offline access by default. Offline revocation cannot be instantaneous; the final lease/event-close policy is open.

## Release priorities

Phase 1 is the operational MVP: API contract, talk/hall model, uploads/version/defaults, validation/scanning, USB import, SQLite package, online/LAN sync, folders, manual PowerPoint, essential timers, basic security/logs, and recovery. Phase 2 is monitoring/readiness/reconciliation/recovery improvements. Phase 3 is advanced control and automation. Existing Phase 2/3 implementation is preserved even when its release priority changes.

## Acceptance and dependencies

Acceptance requires testable evidence for each workflow, including offline/reconnect, hash verification, no active-file replacement, multi-hall assignment, timer stale/reconcile, readiness scope, recovery, and hardware compatibility. Dependencies include Omar Nafea's API, antivirus selection, LAN protocol, hardware inventory, Office/Windows compatibility, and CTO architecture approval.

## Out of scope for initial release

Custom presentation viewing; automatic OBS production control; unapproved website remote commands; silent default replacement; destructive version deletion; a duplicate permanent web platform; and a complete WPF-to-web rewrite.

## Known limitations and open decisions

Real API contracts, production authentication, antivirus technology, internet-outage scanning fallback, offline authorization policy, transfer protocol, performance limits, hardware acceptance, Laravel implementation responsibility, local-hosting/recovery strategy, and WPF/web-first/hybrid selection remain open. No statement in this PRD claims these are implemented or approved.
