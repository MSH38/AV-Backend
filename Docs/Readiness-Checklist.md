# Technite AV System — Readiness Checklist

**Revision:** 2026-12-20 | **Status:** proposed operational checklist

## Blocking conditions

| Condition | Scope | Required action |
|---|---|---|
| Malware detected | File/version | Quarantine/reject; never distribute |
| Corrupted or invalid presentation | File/version | Reject and request a new version |
| Incomplete or invalid transfer | File/device/version | Keep not-ready; retry or recover |
| Required playback software unavailable | Device/hall | Escalate before using that target |

## Warnings

| Condition | Scope | Required action |
|---|---|---|
| Missing future presentation | Talk/hall | Warn and escalate; do not block unrelated session start |
| Newer unapproved/unselected version | Talk/presentation | Review with speaker/operator |
| Internet unavailable | Event/device | Continue LAN/local operation when available; reconcile later |
| Backup device unavailable | Hall/event | Acknowledge and escalate operational risk |

Warnings require actor, timestamp, acknowledgement, escalation state, and resolution note. A blocker must identify whether it affects a file, device, talk, hall, or whole event. Missing future files are not automatically event blockers.

## Preflight

Verify event/day/hall assignments, device identity and LAN presence, current manifest, default versions, successful validation/scan, SHA-256 local files, PowerPoint availability, timer authority, recovery destination, logs, and backup status. Distinguish internet, LAN, device, and service failures.
