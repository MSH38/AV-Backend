# Technite AV System — ERD and Data Dictionary

**Revision:** 2026-12-20 | **Status:** proposed model; production table names are not confirmed

The diagram uses proposed logical entities, not claims about existing Technite production schemas. Laravel owns cloud PostgreSQL migrations; EF Core owns the local SQLite schema.

## Proposed cloud ERD

```mermaid
erDiagram
  COMPANY_USER ||--o{ TALK_SPEAKER : participates
  EVENT ||--o{ HALL : contains
  EVENT ||--o{ SESSION : contains
  HALL ||--o{ SESSION : hosts
  SESSION ||--o{ TALK : schedules
  TALK ||--o{ TALK_SPEAKER : has
  SPEAKER ||--o{ TALK_SPEAKER : assigned
  TALK ||--o{ PRESENTATION : owns
  PRESENTATION ||--o{ PRESENTATION_VERSION : has
  PRESENTATION ||--o| DEFAULT_PRESENTATION_VERSION : selects
  PRESENTATION_VERSION ||--o{ VALIDATION_SCAN : assessed
  PRESENTATION_VERSION ||--o{ TRANSFER : distributed
  DEVICE ||--o{ EVENT_HALL_DEVICE_ASSIGNMENT : assigned
  HALL ||--o{ EVENT_HALL_DEVICE_ASSIGNMENT : serves
  PRESENTATION_VERSION ||--o{ LOCAL_FILE_AVAILABILITY : manifests
  TALK ||--o{ READINESS_CHECK : checked
  EVENT ||--o{ AUDIT_EVENT : records
```

## Entity contract

| Entity | Key and required relationships | Cardinality/constraints | Owner and rule |
|---|---|---|---|
| Event | internal PK; unique external Event ID | 1 to many halls/sessions/talks | Main Technite system |
| Hall | PK; Event FK; unique external Hall ID within source | Many halls per event | Main system; explicit assignment |
| Session | PK; Event FK; Hall FK; external Session ID | Many sessions per hall | Main system; validated hall mapping |
| Talk | PK; Session FK; external Talk ID unique in event | Many talks per session | Main system; presentation anchor |
| Speaker | PK; external Speaker ID | Many talks via join | Main system |
| TalkSpeaker | Talk FK + Speaker FK | Unique pair; supports multiple speakers | Main system relationship |
| Presentation | PK; Talk FK | Many per talk; no Speaker-only ownership | AV extension |
| PresentationVersion | PK; Presentation FK; immutable number/ID, SHA-256, size, object key | Unique presentation/version; hash immutable | AV extension; no destructive replacement |
| DefaultPresentationVersion | Presentation FK + Version FK | At most one; version must belong to presentation | Explicit selection or eligible fallback |
| UploadAuthorization | scoped Talk/event/user, expiry, token hash | Never speaker-only scope | AV extension; no invented API |
| ValidationScan | Version FK, status, scanner result, timestamp | Multiple attempts allowed; no silent approval | Malware/file validation evidence |
| Device | PK; stable external device ID, role | Identity is not assignment | AV/device registry |
| EventHallDeviceAssignment | Event/Hall/Device FKs, validity interval | Explicit scope; no ambiguous overlap | AV extension |
| Transfer | Version/target/attempt IDs, method, progress, outcome | Idempotent attempts and durable failure state | AV extension |
| LocalFileAvailability | Version/device, path, hash, verified state | Ready only after complete hash verification | Cloud observation of local state |
| ReadinessCheck | scope, code, result, evidence | Result scope is file/device/talk/hall/event | Blocking/warning taxonomy |
| AuditEvent | actor/device/event, action, target, before/after, correlation ID | Append-only | Cloud audit; local outbox while offline |

Stable external IDs are required for Event, Hall, Session, Talk, and Speaker. Proposed relationships are not production contracts until Omar Nafea's API is supplied.

## Local SQLite model

The local event package contains an event snapshot, days/halls/sessions/talks/speakers, presentation/version manifest, default selections, event-hall-device assignments, local file paths and hashes, synchronization attempts/checkpoints, pending operations, readiness observations, timer state/replica, recovery metadata, and an audit outbox. It contains only the bounded event and local operational state; it is not the global identity or event authority.

## Invariants

1. A presentation cannot reference a talk from another event.
2. A default version must belong to its presentation and be eligible, unless an explicit review state records why it is not yet eligible.
3. A file is not ready until transfer completion and SHA-256 verification succeed.
4. Open/prepared/live files cannot be silently replaced.
5. Cloud reconciliation preserves immutable versions and conflicting selections for explicit resolution.
