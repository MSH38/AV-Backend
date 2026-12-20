# Technite AV System — Implementation Status

**Revision:** 2026-12-20 | **Evidence basis:** repository source, focused persistence tests, and existing acceptance records; local talk-based ERD alignment verified on `feature/local-data-model-alignment`

| Capability | Status | Evidence/limit |
|---|---|---|
| Native WPF desktop shell | Implemented and verified in focused/native acceptance | Existing source and Demo Acceptance record |
| Framework baseline | Migrated and verified | .NET 10 / `net10.0-windows`, EF Core 10.0.16, SQLite provider 10.0.16, Npgsql EF provider 10.0.4; no domain-model migration performed |
| Demo Mode/static data | Implemented and verified as demo-only | Explicit demo boundary; not production integration |
| Local SQLite event persistence | Implemented and focused-verified | Event/day/hall/session/talk/speaker/device graph, talk-keyed presentations, immutable versions, default/runtime version state, and compatibility migration are covered; lifecycle services remain pending |
| Timers/cues and DEC-004 authority | Implemented and focused-verified | Media Server authority, receiver stale/reconnect behavior; hardware isolation pending |
| OBS monitoring/browser sources/speaker graphics | Implemented and accepted within documented read-only boundary | OBS production mutation intentionally not performed |
| D1 pairing/discovery | Implemented and focused-verified | Cross-PC/network acceptance pending |
| D2 device health | Implemented and focused-verified | Same-PC evidence; target hardware pending |
| D3 remote screen viewing | Implemented and focused-verified | Same-Windows-session evidence; cross-PC/protected-content/performance pending |
| D4 remote input | Implemented and focused-verified | Separate physical PC/session, DPI, PowerPoint coexistence pending |
| Real Laravel/website API integration | Blocked by unavailable APIs | No real API response supplied |
| Production authentication/authorization | Planned/pending contract | Demo/admin state is not production identity |
| Talk-keyed local presentation ownership | Implemented and focused-verified | Presentations now support stable talk ownership; legacy speaker-folder rows remain nullable and require explicit reconciliation |
| Antivirus and server-side validation | Planned/open | Scanner and full-outage fallback unselected |
| Online/LAN file synchronization | Planned/open | Protocol, durable journal, and receiver acceptance pending |
| Conference hardware acceptance | Pending | Windows 11, Acer/Toshiba, multi-PC LAN, PowerPoint/OBS coexistence not verified |

The local data-model milestone does not include Laravel/PostgreSQL changes, LAN transfer, synchronization, antivirus, or the full presentation lifecycle. Demo fixtures remain clearly non-production evidence.
