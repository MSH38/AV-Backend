# Technite AV System — Canonical Architecture Addendum

**Revision:** 2026-12-20
**Status:** proposed target architecture; documentation only
**Authority:** [Architecture-Decisions.md](Architecture-Decisions.md)

This addendum is the active architecture reference for the CTO discussion. Earlier architecture drafts remain historical evidence and are superseded where they conflict with this document. This revision does not change source code, migrations, dependencies, runtime behavior, or the existing WPF application.

## Ownership and topology

The main Technite system remains authoritative for events, halls, sessions, agenda/talks, speakers, company users, and authentication. AV-specific tables and APIs extend that system; they do not create a duplicate authoritative event or speaker database.

```text
Internet
   |
Router
   |
Ethernet switch
   +-- AV Preparation Laptop
   +-- Media Server Laptop (one operational context per hall)
   +-- Podium Laptop (one assigned event/hall)
   +-- ...additional Media Server/Podium pairs

Main Technite/Laravel API ---- PostgreSQL metadata
            |
            +------------------ Cloudflare R2 presentation binaries
```

Laravel owns production PostgreSQL schema/migrations. .NET owns the native WPF desktop and local EF Core SQLite. Presentation binaries remain in R2 and verified local files, never database blobs. The final Laravel implementation responsibility is open.

## Hall, talk, and presentation rules

An event supports multiple simultaneous halls. Each talk has an explicit Hall ID or a validated session relationship. Device assignments are explicit for event and hall; names, IPs, and discovery announcements cannot infer scope.

Presentations are keyed by Talk ID, not only Speaker ID. One speaker may have multiple talks and one talk may have multiple speakers. Each talk has zero or more logical presentations, and each presentation has immutable versions. The default version belongs to that presentation.

These states are distinct: latest uploaded; latest eligible after validation/scanning; explicitly selected default; and currently opened/live. The speaker and AV operator select the default during the approximately 30-minute review. If no explicit selection exists, the latest successfully validated eligible version may be selected. A newer upload never silently overrides an explicit default or an active/open presentation.

## Canonical operator-facing folder layout

```text
Event/
  Agenda/
    Day/
      Hall/
        Speaker Name/
          Talk ID - Talk Name/
            Default Presentation.ext
            old-versions/
              Version 001/
              Version 002/
  Designs/
  Timers/
  Logs/
  Recovery/
```

Stable IDs and immutable version references are primary identifiers. Names are display/path components only. Day/hall moves update relative paths atomically without changing identity, hashes, or history. Moves/replacements are deferred while a file is open; interrupted operations preserve the last verified state and produce recoverable work.

## Synchronization, timer, and control boundaries

The local package continuously reconciles late uploads whenever internet connectivity exists. When internet fails, LAN distribution of successfully scanned files continues if the switch, router/LAN, and assigned devices remain available. Transfers require authentication, event/hall/talk authorization, staging, resumable/retry-safe progress, SHA-256 verification, and an atomic ready transition. Incomplete or corrupted files cannot become playable. The exact LAN protocol remains open.

DEC-004 is preserved: the Media Server is the sole timer authority for its hall. Podium receivers accept only newer authenticated state, may display visibly stale/interpolated state during disconnect, and reconcile after reconnect. PowerPoint continues independently. The Media Server Live Control Board may provide authorized viewing and future input control with explicit consent, visible status, local cancellation, authentication, and audit. OBS remains the production controller; website remote operational commands are not an initial-release requirement.

## Proposed CTO alternative

The proposed primary web application, locally hosted conference web application, AV-Laptop backup environment, and lightweight Windows Agent are documented as an option. Native Windows components remain required for screen capture, OS mouse/keyboard input, local files, PowerPoint, and OBS integration. The final choice between existing WPF, web-first with Windows Agents, and hybrid reuse of .NET services requires CTO approval. No rewrite is approved.

## Technology direction

The verified repository baseline is .NET 8/WPF/EF Core 8 with SQLite and Windows integrations. The target direction is .NET 10 LTS, EF Core 10, Laravel 13, compatible supported PHP, PostgreSQL, SQLite, and native Windows components. No migration is claimed or authorized by this revision. Windows 10/11 are current development/test environments; Windows 11 is the proposed production platform pending hardware and Office compatibility checks, including Acer Linux laptops and Toshiba laptops.

## Open decisions

Final API contract; antivirus technology and complete-outage fallback; offline authorization expiry/revocation/event-close policy; LAN transfer protocol; measurable performance thresholds; hardware compatibility; Laravel responsibility; local hosting/backup/recovery deployment; and WPF versus web-first versus hybrid architecture remain open.
