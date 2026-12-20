# Technite AV System — Implementation Status

**Revision:** 2026-12-20 | **Evidence basis:** repository source, focused D5 loopback tests, and existing acceptance records; D5 implementation is verified on local `main` pending physical-device acceptance

| Capability | Status | Evidence/limit |
|---|---|---|
| Native WPF desktop shell | Implemented and verified in focused/native acceptance | Existing source and Demo Acceptance record |
| Framework baseline | Migrated and verified | .NET 10 / `net10.0-windows`, EF Core 10.0.16, SQLite provider 10.0.16, Npgsql EF provider 10.0.4; no domain-model migration performed |
| Demo Mode/static data | Implemented and verified as demo-only | Explicit demo boundary; not production integration |
| Local SQLite event persistence | Implemented and focused-verified | Event/day/hall/session/talk/speaker/device graph, talk-keyed presentations, immutable versions, default/runtime version state, and compatibility migrations are covered |
| Timers/cues and DEC-004 authority | Implemented and focused-verified | Media Server authority, receiver stale/reconnect behavior; hardware isolation pending |
| OBS monitoring/browser sources/speaker graphics | Implemented and accepted within documented read-only boundary | OBS production mutation intentionally not performed |
| D1 pairing/discovery | Implemented and focused-verified | Cross-PC/network acceptance pending |
| D2 device health | Implemented and focused-verified | Same-PC evidence; target hardware pending |
| D3 remote screen viewing | Implemented and focused-verified | Same-Windows-session evidence; cross-PC/protected-content/performance pending |
| D4 remote input | Implemented and focused-verified | Separate physical PC/session, DPI, PowerPoint coexistence pending |
| Real Laravel/website API integration | Blocked by unavailable APIs | No real API response supplied |
| Production authentication/authorization | Planned/pending contract | Demo/admin state is not production identity |
| Talk-keyed local presentation ownership | Implemented and focused-verified | Presentations now support stable talk ownership; legacy speaker-folder rows remain nullable and require explicit reconciliation |
| Presentation lifecycle and canonical folders | Implemented and focused-verified | Real local-file registration, SHA-256 deduplication, immutable internal storage, default resolution, open-version protection, canonical agenda folders, operation journaling, and recovery are covered; production scanning and LAN transfer remain separate milestones |
| USB file import and local readiness | Implemented and focused-verified | Extension/header/size/macro checks, manifest creation, SHA-256 validation, scanner boundary, persisted readiness checks, and explicit not-ready state until scan approval are covered; no antivirus engine is configured |
| Durable presentation synchronization | Implemented and focused-verified | Persistent version/device/hall queue, transport-independent state machine, controlled local transport, staging/finalization verification, retry/cancellation, restart reconciliation, and active-version protection are covered; production LAN transport remains unavailable |
| Antivirus and server-side validation | Planned/open | Scanner and full-outage fallback unselected |
| D5 authenticated LAN presentation transfer | Implemented and focused-verified | Versioned HTTPS/mTLS transport and receiver, explicit event/hall/device transfer permission, staged streaming, SHA-256/size verification, disk limits, cancellation, retry/reconciliation, active-file protection, destination readiness, and fail-closed antivirus boundary; physical multi-device/network acceptance remains pending |
| Conference hardware acceptance | Pending | Windows 11, Acer/Toshiba, multi-PC LAN, PowerPoint/OBS coexistence not verified |

The D5 milestone does not include Laravel/PostgreSQL changes, a selected antivirus engine, or PowerPoint automation. The default scanner remains unavailable by design until an approved engine is connected; the receiver fails closed when scanning is unavailable and synchronization refuses versions that are not ready. D5 loopback tests use controlled certificates, databases, files, and scanners; they are not physical-device acceptance. Legacy speaker-based presentations with no Talk ID remain preserved and require explicit reconciliation. Demo fixtures remain clearly non-production evidence.
