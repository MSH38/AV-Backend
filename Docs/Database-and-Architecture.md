# Technite AV System — Selected Technology and Architecture

## Canonical 2026-12-20 update

The active architecture is [Architecture-Canonical-2026-12-20.md](Architecture-Canonical-2026-12-20.md). This document is retained as historical/reference material and its older sections are superseded where they conflict, including speaker-only presentation ownership, older folder examples, conditional Laravel ownership, and any implication that real APIs, antivirus, or file transfer are implemented.

## Approved decision authority and implementation hold

Scope update, 2026-12-10: later explicit user instructions authorize the Timers & Cues increment. DEC-004 records Media Server timer authority. References below to the implementation hold must not be read as requiring reapproval of that authorized timer work; unrelated development and production migration changes remain outside scope.

The [architecture decision register](Architecture-Decisions.md) records explicitly approved DEC-001 (Laravel owns the AV Cloud API and production PostgreSQL schema/migrations; .NET owns WPF and local SQLite), DEC-002 (Talk 0..N Presentations, each Presentation belongs to one Talk initially and can have multiple immutable Versions, explicit default selection), and DEC-003 (implementation hold). DEC-001/002 are approved designs, not implemented changes.

These decisions supersede conflicting historical recommendations below, including conditional Laravel ownership and unqualified EF Core cloud migration ownership. Existing migrations and databases must not be modified. No source/API/schema/WPF implementation may resume until manual testing is completed and the project owner explicitly authorizes it. Use the [manual testing checklist](Manual-Testing-Checklist.md) for current-functionality review.

## Decisions

### Media Server / Podium authority correction — 2026-12-10

[DEC-004](Architecture-Decisions.md#dec-004--media-server-operational-authority-and-podium-independence) supersedes older specifications that place authoritative timer control on the Podium. The Media Server/AV Operator is the single operational timer authority; the existing local timer remains the basis of control. Podium receivers render received state and may interpolate between updates, but must reconcile to Media Server state and must not create competing authoritative sessions.

Podium staff retain normal independent local presentation operation. Timer outputs require real display enumeration and explicit manual logical-role assignments, support multiple destinations, and must not interfere with or steal focus from audience presentation playback. No display role or capture isolation is inferred from Windows numbering. Remote control remains subject to authorization; this correction is not evidence that transport, receivers, display isolation or remote input already work.

- Cloud database: PostgreSQL.
- Local database: one SQLite database per event package, named with the event name and year.
- Cloud production schema/migrations: Laravel only (DEC-001). Local SQLite ORM/migrations: Entity Framework Core 8. Existing EF Core cloud artifacts remain unchanged historical prototypes/references.
- Presentation binaries: Cloudflare R2 plus the local event package; never stored in PostgreSQL or SQLite.
- Identity: external company identity subject; this application does not store passwords.
- IDs: internal UUID primary keys and unique external IDs from the company API.
- Audit: append-only audit events with actor, device, event, action, target, result, correlation ID, before/after JSON, and timestamp.

## Architecture

```text
Company Identity + Conference API
              |
              v
      Cloud AV API 
              |
     +--------+---------+
     |                  |
     v                  v
PostgreSQL          Cloudflare R2
metadata            presentation binaries
     ^                  ^
     | sync              | signed download
     +--------+---------+
              |
       Windows Desktop App
              |
    EventName-YYYY.sqlite
    EventName-YYYY/Files/
```

Under DEC-001, Laravel owns the AV Cloud API and production PostgreSQL schema/migrations; .NET owns native WPF and local SQLite persistence/migrations. This repository contains domain/persistence prototypes, not a second production PostgreSQL migration authority. Authenticated event metadata, R2 access and offline synchronization describe the intended architecture, not currently connected desktop functionality. Implementation remains on hold under DEC-003.

## Local event package

Each selected event is isolated in its own folder and database:

```text
EventName-2026/
  EventName-2026.sqlite
  Files/
    Presentations/
  Agenda/
  Designs/
  Timers/
  Logs/
  Recovery/
```

The local schema is a Phase 2 deliverable. It will contain the event snapshot, normalized agenda rows, local overrides, presentation metadata, local file states, live/timer state, readiness results, synchronization queue, and outbound audit queue. It will not replace the cloud database or synchronize presentation files through database blobs.

## Cloud ERD

```mermaid
erDiagram
    USER ||--o{ USER_ROLE : has
    ROLE ||--o{ USER_ROLE : assigned
    ROLE ||--o{ ROLE_PERMISSION : grants
    PERMISSION ||--o{ ROLE_PERMISSION : contains
    HALL_SETUP ||--o{ DEVICE : registers
    HALL_SETUP ||--o{ EVENT_HALL_ASSIGNMENT : hosts
    EVENT ||--o{ EVENT_HALL_ASSIGNMENT : assigned
    EVENT ||--o{ AGENDA_SNAPSHOT : has
    AGENDA_SNAPSHOT ||--o{ AGENDA_ITEM : contains
    EVENT ||--o{ EVENT_SPEAKER : includes
    SPEAKER ||--o{ EVENT_SPEAKER : participates
    EVENT_SPEAKER ||--o{ AGENDA_ITEM : scheduled_for
    EVENT_SPEAKER ||--o{ PRESENTATION : owns
    PRESENTATION ||--o{ PRESENTATION_VERSION : versions
    PRESENTATION_VERSION ||--o{ DEVICE_FILE_STATE : synchronized_to
    DEVICE ||--o{ DEVICE_FILE_STATE : stores
    EVENT_SPEAKER ||--o{ UPLOAD_LINK : receives
    EVENT ||--o{ READINESS_CHECK : validates
    USER ||--o{ AUDIT_EVENT : performs
    DEVICE ||--o{ AUDIT_EVENT : emits
    EVENT ||--o{ AUDIT_EVENT : concerns

    USER { uuid id PK string external_subject UK }
    ROLE { uuid id PK string name UK }
    PERMISSION { uuid id PK string code UK }
    HALL_SETUP { uuid id PK string name string hall_name }
    DEVICE { uuid id PK string external_device_id UK uuid hall_setup_id FK }
    EVENT { uuid id PK string external_event_id UK string title string status }
    EVENT_HALL_ASSIGNMENT { uuid id PK uuid event_id FK uuid hall_setup_id FK datetime assigned_at datetime released_at }
    AGENDA_SNAPSHOT { uuid id PK uuid event_id FK int snapshot_number string raw_payload_json }
    AGENDA_ITEM { uuid id PK uuid agenda_snapshot_id FK uuid event_speaker_id FK string title }
    SPEAKER { uuid id PK string external_speaker_id UK string display_name }
    EVENT_SPEAKER { uuid id PK uuid event_id FK uuid speaker_id FK string display_name }
    PRESENTATION { uuid id PK uuid event_speaker_id FK uuid default_version_id FK string title }
    PRESENTATION_VERSION { uuid id PK uuid presentation_id FK int version_number string r2_object_key string local_relative_path }
    UPLOAD_LINK { uuid id PK uuid event_speaker_id FK string token_hash UK datetime expires_at }
    DEVICE_FILE_STATE { uuid id PK uuid device_id FK uuid presentation_version_id FK string status }
    READINESS_CHECK { uuid id PK uuid event_id FK string code string result }
    AUDIT_EVENT { uuid id PK uuid actor_user_id FK uuid device_id FK uuid event_id FK string action json before_json json after_json }
```

## Migration commands

From the repository root:

```powershell
dotnet restore AVSystem.sln
dotnet build AVSystem.sln
dotnet ef database update --project src/AVSystem.Infrastructure --startup-project src/AVSystem.Infrastructure --context AVSystem.Infrastructure.Persistence.Cloud.CloudDbContext
```

To create a later migration:

```powershell
dotnet ef migrations add MigrationName --project src/AVSystem.Infrastructure --startup-project src/AVSystem.Infrastructure --context AVSystem.Infrastructure.Persistence.Cloud.CloudDbContext --output-dir Persistence/Cloud/Migrations
```

The design-time factory currently uses a local PostgreSQL development connection string. Production configuration must provide the connection string through the future API/host configuration and secret storage.

## Recommended presentation-upload ownership

Presentation uploads should be handled by the AV System website/API, not by the Technite main website.

The Technite main website remains responsible for official event, agenda, and speaker data. The AV System website receives or synchronizes those records, but owns the presentation workflow because it also owns:

- presentation versioning;
- checksum and file validation;
- R2 storage;
- device synchronization;
- local offline availability;
- approval and default-version selection;
- presentation audit history.

This avoids storing the same presentation in two R2 folders. The recommended ownership is:

```text
Technite Main Website
  Owns events, agendas, and speaker identities

AV System Website/API
  Owns presentation upload, validation, versions, approvals, and synchronization

Cloudflare R2
  Stores one authoritative AV presentation object per uploaded version
```

The AV System website should expose a speaker-scoped upload link or upload API. The main site can link the speaker to that upload page using the event and speaker identifiers received from the Technite API.

If the main site must continue showing upload status, the AV System API can provide a webhook or callback endpoint. The main site should not upload a second copy of the presentation.

Recommended R2 layout:

```text
events/{external-event-id}/speakers/{external-speaker-id}/presentations/{presentation-id}/versions/{version-id}/file.ext
events/{external-event-id}/recovery/{package-id}/package.zip
```

Every version gets a new immutable object key. No object is overwritten.

## PostgreSQL storage plan

PostgreSQL is the shared cloud database. It stores metadata, relationships, synchronization state, permissions, and history. It does not store presentation or recovery-package binaries.

### Identity and authorization

| Table | Purpose |
|---|---|
| `Users` | External identity subject, name, email, active status |
| `Roles` | Seeded and custom roles |
| `Permissions` | Granular permission codes |
| `UserRoles` | User-to-role assignments |
| `RolePermissions` | Role-to-permission assignments |

Passwords are not stored. Authentication is delegated to the company identity provider.

### Events and agenda

| Table | Purpose |
|---|---|
| `Events` | Internal UUID, external event ID, title, dates, venue, location, status |
| `HallProductionSetups` | Reusable configuration for each physical hall |
| `EventHallAssignments` | Which hall setup runs an event and for which period |
| `AgendaSnapshots` | Immutable version of the official agenda, including raw JSON |
| `AgendaItems` | Searchable rows from each agenda snapshot |
| `Speakers` | Reusable external speaker/doctor profile |
| `EventSpeakers` | Speaker participation and event-specific display data |

Each agenda update creates a new `AgendaSnapshot`. Existing snapshots are never overwritten. A moved doctor is represented by changed `AgendaItems` in the new snapshot; the doctor and presentation records remain stable.

### Presentations and files

| Table | Purpose |
|---|---|
| `Presentations` | Logical presentation belonging to an event speaker |
| `PresentationVersions` | Immutable upload version, checksum, R2 key, local path, validation and approval state |
| `UploadLinks` | Hashed, scoped, expiring speaker upload links |
| `DeviceFileStates` | File availability and transfer status per device |

The database stores `R2ObjectKey`, `ChecksumSha256`, file size, content type, and `LocalRelativePath`. It does not store the file content.

### Devices, readiness, recovery, and audit

| Table | Purpose |
|---|---|
| `Devices` | Registered laptops and their permanent identity |
| `ReadinessChecks` | Event readiness results and critical failures |
| `RecoveryPackages` | Recommended future table for package metadata and R2 key |
| `AuditEvents` | Append-only actor, device, event, action, target, result, correlation, and before/after data |

Future cloud tables will cover live sessions, timer sessions, OBS status events, logical outputs, remote-access sessions, local overrides, and offline authorization leases.

## Per-event SQLite storage plan

Each selected event gets its own local database and folder. The database name is based on the event name and year, with a safe slug used for the actual filename:

```text
EventName-2026/
  EventName-2026.sqlite
  Agenda/
    Version-001/
    Version-002/
  Speakers/
    Speaker-{stable-id}/
      Presentations/
  Recovery/
  Logs/
```

SQLite stores the minimum operational data required for offline work:

| Local table | Purpose |
|---|---|
| `LocalEvent` | Selected event identity, name, year, lifecycle, and sync metadata |
| `LocalAgendaSnapshots` | Downloaded immutable agenda versions |
| `LocalAgendaItems` | Day, session, speaker, title, time, duration, and order |
| `LocalOverrides` | Skip, move, rename, reorder, timing, absence, and unexpected-speaker changes |
| `LocalSpeakers` | Event speaker data needed by the live board |
| `LocalPresentations` | Presentation/version metadata and R2 references |
| `LocalFiles` | Local relative path, checksum, size, staging path, and readiness |
| `LocalDeviceAssignments` | Devices assigned to this event and their roles |
| `LocalSyncQueue` | Pending downloads, uploads/status reports, retries, and cursors |
| `LocalLiveSessions` | Prepared/live/closed presentation state |
| `LocalTimerSessions` | Actual timer state and manual adjustments |
| `LocalReadinessChecks` | Local checklist results |
| `LocalAuditQueue` | Audit events waiting to be submitted to the cloud |

SQLite does not store the official global user directory, all events, or permanent cloud authorization data. It stores only the bounded event package and the local operational state required by the device.

The local file path is controlled by the desktop application. A download is first written to a staging file, checksum-verified, and then atomically promoted to the final path. A live or prepared file is never overwritten.

## Local event folder architecture

The desktop application creates one local package for each selected event. The event package name uses a safe event name and year:

```text
{EventName}-{Year}/
```

Example:

```text
International-Cardiology-Congress-2026/
  International-Cardiology-Congress-2026.sqlite

  Agenda/
    current-agenda.json
    agenda-manifest.json

  Days/
    Day-01/
      Doctor-42-Dr-Ahmed-Ali/
        Presentations/
          Presentation-501/
            Version-001/
              presentation.pptx
            Version-002/
              presentation.pptx
        speaker.json
        folder-manifest.json

      Doctor-77-Dr-Mona-Hassan/
        Presentations/
          Presentation-615/
            Version-001/
              presentation.pdf
        speaker.json
        folder-manifest.json

    Day-02/
      Doctor-91-Dr-Omar-Saleh/
        Presentations/
          Presentation-702/
            Version-001/
              presentation.mp4
        speaker.json
        folder-manifest.json

  Designs/
  Timers/
  Sync/
    staging/
    failed/
  Recovery/
  Logs/
```

### Folder responsibilities

| Folder | Responsibility |
|---|---|
| `{EventName}-{Year}.sqlite` | Local event database, synchronization state, paths, live state, readiness, and audit queue |
| `Agenda/` | Only the latest synchronized agenda files and manifest; no separate physical folder is created for every agenda version |
| `Days/Day-XX/` | Current operational day assignments from the latest synchronized agenda |
| `Days/Day-XX/Doctor-{stable-id}-{name}/` | Complete local folder for one doctor/speaker assigned to that day |
| `Presentations/` | All logical presentations belonging to that doctor for this event |
| `Version-XXX/` | Immutable local copy of one presentation version |
| `Designs/` | Event branding and local screen assets |
| `Timers/` | Event timer and cue configuration files |
| `Sync/staging/` | Incomplete downloads and temporary files only |
| `Sync/failed/` | Quarantined files that failed validation or checksum verification |
| `Recovery/` | Locally generated recovery exports and restore staging |
| `Logs/` | Local diagnostic logs; audit records are stored in SQLite and queued for cloud submission |

### Stable identifiers and paths

Folder names contain a stable external or internal speaker identifier. The display name is included only for operator readability and may change without changing the identity:

```text
Doctor-{SpeakerId}-{SafeDisplayName}/
Presentation-{PresentationId}/
Version-{VersionNumber}/
```

The SQLite database remains authoritative for the exact relative paths. The folder manifest and file checksum provide a second integrity check during startup and recovery.

### Moving a doctor between days

When a new agenda is synchronized and a doctor changes from Day 2 to Day 1, the desktop application performs this operation:

```text
Before:
Days/Day-02/Doctor-42-Dr-Ahmed-Ali/

After:
Days/Day-01/Doctor-42-Dr-Ahmed-Ali/
```

The application must:

1. Receive and validate the new agenda.
2. Determine the doctor’s old and new day assignments.
3. Ensure the target Day folder exists.
4. Move the complete doctor folder locally; do not copy it.
5. Update all affected SQLite relative paths in one transaction.
6. Recalculate or verify the folder manifest.
7. Record the move in the local audit queue.
8. Report the new synchronization state to the cloud when connected.

The operation preserves the doctor ID, presentation IDs, version IDs, files, checksums, approval status, and R2 object keys. It does not re-download the presentations and does not create duplicate doctor folders.

If the move fails, the database transaction must roll back and the original folder must remain usable. A folder must never be reported as moved when the physical move or database update is incomplete.

### Presentation version preservation

Presentation versions are immutable local files:

```text
Doctor-42-Dr-Ahmed-Ali/
  Presentations/
    Presentation-501/
      Version-001/presentation.pptx
      Version-002/presentation.pptx
      Version-003/presentation.pptx
```

A new upload creates a new version folder. It never replaces `Version-001` or overwrites a file that is prepared or live. The local path changes only when the doctor’s complete folder moves to another day.

## Presentation upload flow

```mermaid
flowchart TD
    A[Speaker opens AV System upload link] --> B[AV API validates event and speaker scope]
    B --> C[Upload presentation to AV API or R2 upload URL]
    C --> D[Validate extension MIME size and malware result]
    D --> E[Calculate SHA-256 checksum]
    E --> F[Create immutable PresentationVersion in PostgreSQL]
    F --> G[Store one object in AV R2 path]
    G --> H[Mark version valid and available]
    H --> I[Select newest valid version as default candidate]
    I --> J[Notify connected desktop clients]
    J --> K[Desktop downloads using short-lived signed URL]
    K --> L[Desktop verifies checksum and promotes local file]
```

If the Technite main site displays the upload status, it receives a callback from the AV API. It does not create a second R2 copy.

## Official agenda synchronization flow

```mermaid
flowchart TD
    A[Technite Main API] --> B[AV synchronization service]
    B --> C[Validate external event and speaker IDs]
    C --> D[Store normalized event and speaker data]
    D --> E[Store immutable raw AgendaSnapshot]
    E --> F[Store normalized AgendaItems]
    F --> G{Existing active agenda?}
    G -->|No| H[Make snapshot active]
    G -->|Yes| I[Generate agenda diff]
    I --> J[Show added moved removed and changed speakers]
    J --> K[Authorized operator approves or keeps local plan]
    K --> L[Create LocalOverride or activate approved snapshot]
    H --> M[Publish manifest to desktop devices]
    L --> M
```

A doctor moving from Day 2 to Day 1 changes agenda rows only. The stable speaker folder and presentation versions remain intact:

```text
Agenda Version 1: Day 2 -> Speaker 42
Agenda Version 2: Day 1 -> Speaker 42
Speaker folder:  Speakers/Speaker-42/Presentations/  (unchanged)
```

## Cloud-to-desktop synchronization flow

```mermaid
sequenceDiagram
    participant D as Desktop App
    participant API as AV System API
    participant DB as PostgreSQL
    participant R2 as Cloudflare R2

    D->>API: Authenticate and request event manifest
    API->>DB: Read approved event and file metadata
    DB-->>API: Agenda, speakers, versions, checksums, assignments
    API-->>D: Manifest delta
    D->>API: Request signed URL for required version
    API->>R2: Create short-lived signed download URL
    R2-->>API: Signed URL
    API-->>D: Signed URL and expected checksum
    D->>R2: Download to staging path
    D->>D: Verify checksum and atomically promote file
    D->>API: Report available/failed state
    API->>DB: Persist DeviceFileState and audit event
```

## Offline event operation flow

```mermaid
flowchart LR
    A[Cloud event manifest] --> B[Download to event SQLite and local folder]
    B --> C[Checksum verified]
    C --> D[Internet unavailable]
    D --> E[Podium continues from local files]
    D --> F[Operator applies local override]
    D --> G[Local audit and sync queue]
    E --> G
    F --> G
    G --> H[Connection restored]
    H --> I[Reconcile manifest and submit queued events]
    I --> J[Cloud PostgreSQL updated]
```

## R2 access rules

- The Technite main site may read or write only its own R2 prefix if it shares the bucket.
- The AV System owns the AV presentation prefix.
- The desktop application receives short-lived signed URLs and never receives permanent R2 credentials.
- Presentation objects are immutable and versioned by object key.
- A file appearing in R2 is not considered a valid presentation until PostgreSQL metadata and checksum validation succeed.
- Webhooks notify the AV API about business changes; R2 object presence alone is not the business source of truth.

## Application architecture

The system has two applications and one external system:

```text
┌──────────────────────────────┐
│ Technite Main Website         │
│ Official events/agendas/data  │
└──────────────┬───────────────┘
               │ API + webhook/callback
               v
┌─────────────────────────────────────────────────────┐
│ AV System Website/API — Laravel                     │
│                                                     │
│ Auth adapter | Event sync | Uploads | R2 | Devices  │
│ Live board  | Audit      | Queues  | API            │
└──────────────┬───────────────────────┬──────────────┘
               │                       │
               v                       v
       ┌───────────────┐       ┌────────────────┐
       │ PostgreSQL    │       │ Cloudflare R2  │
       │ Metadata      │       │ Binary files   │
       └───────────────┘       └────────────────┘
               ^                       ^
               │ API manifest + signed URLs
               │
┌──────────────┴─────────────────────────────────────┐
│ Windows Desktop Application — .NET/WPF             │
│ MVVM UI | local event worker | SQLite | local files │
│ podium | media server | OBS status | LAN control   │
└────────────────────────────────────────────────────┘
```

### Website architecture

The AV System website should be a Laravel application with a modular monolith structure. This keeps the project approachable for a Laravel developer while preserving clear boundaries for later extraction if scale requires it.

```text
Laravel AV System
├── Web UI
│   ├── authentication and user management
│   ├── event preparation
│   ├── agenda and doctor management
│   ├── presentation upload/version management
│   ├── live control board
│   ├── devices and synchronization
│   ├── readiness and recovery
│   └── audit log
├── REST API
│   ├── desktop authentication and device registration
│   ├── event manifest and agenda synchronization
│   ├── signed R2 URL generation
│   ├── device sync reporting
│   ├── local audit submission
│   └── live status and commands
├── Integration layer
│   ├── Technite Main API client
│   ├── incoming webhook endpoint
│   ├── idempotency and retry handling
│   └── agenda diff/reconciliation service
├── Domain services
│   ├── presentation version service
│   ├── agenda synchronization service
│   ├── permission service
│   ├── readiness service
│   └── recovery package service
└── Background workers
    ├── file validation
    ├── R2 upload/finalization
    ├── agenda synchronization
    ├── device notifications
    └── cleanup and retry jobs
```

Recommended Laravel structure:

```text
app/
  Domain/
    Events/
    Agenda/
    Presentations/
    Devices/
    LiveOperations/
    Recovery/
  Http/
    Controllers/Web/
    Controllers/Api/
    Requests/
    Resources/
  Jobs/
  Listeners/
  Policies/
  Services/
  Models/
routes/
  web.php
  api.php
database/
  migrations/
  seeders/
resources/views/
```

Laravel should be the sole owner of the cloud PostgreSQL schema and cloud migrations. The .NET desktop project must not maintain a second set of migrations for the same PostgreSQL tables. The current EF Core cloud migration is a useful prototype/reference; once the Laravel API is the production owner, the production PostgreSQL migrations should live under Laravel `database/migrations`.

## Detailed website architecture

The AV System website should be implemented as a Laravel modular monolith first. It is the central coordination system between the Technite main platform, PostgreSQL, Cloudflare R2, and the Windows desktop clients.

```text
AV System Website
├── Identity and access
│   ├── external identity login
│   ├── users, roles, permissions
│   ├── event/hall authorization
│   └── speaker upload-link authorization
├── Technite integration
│   ├── event, agenda, and speaker import
│   ├── webhook receiver
│   ├── request signing and verification
│   └── retry and idempotency handling
├── Event operations
│   ├── event search and preparation
│   ├── agenda review and diff
│   ├── day/session management
│   └── hall setup assignment
├── Speaker and presentation portal
│   ├── upload links
│   ├── upload form and status
│   ├── immutable version history
│   ├── approval workflow
│   └── default-version selection
├── Storage and synchronization
│   ├── R2 object operations
│   ├── checksums and validation
│   ├── desktop manifests
│   └── signed URLs
├── Live operations
│   ├── current/next speaker
│   ├── timer and cue state
│   ├── podium state
│   ├── OBS status
│   └── remote assistance sessions
├── Readiness and recovery
└── Audit and observability
```

### Website pages

```text
/dashboard
/events
/events/{event}/overview
/events/{event}/agenda
/events/{event}/speakers
/events/{event}/presentations
/events/{event}/devices
/events/{event}/readiness
/events/{event}/recovery
/events/{event}/audit
/live-control
/devices
/halls
/users
/roles
/permissions
/audit
/settings
```

The event overview displays the event identity, dates, venue, lifecycle, active hall setup, active agenda, speaker/presentation counts, readiness failures, connected devices, recovery status, and recent audit activity.

The agenda page displays the current agenda grouped by day and session. It also displays the source version, imported/effective times, changed items, presentation availability, and local execution overrides. When a doctor changes day, the website records the agenda change and the desktop updates its current local folder structure.

The presentation page is grouped by event speaker/doctor and displays the agenda day, presentation count, latest version, default candidate, validation, approval, R2 availability, device availability, checksum, upload time, and full immutable version history.

### Website Laravel structure

```text
app/
  Domain/
    Events/
    Agenda/
    Presentations/
    Devices/
    LiveOperations/
    Recovery/
  Actions/
  Http/
    Controllers/Web/
    Controllers/Api/
    Requests/
    Resources/
  Jobs/
  Listeners/
  Policies/
  Services/
    Technite/
    Storage/
    Synchronization/
database/
  migrations/
  seeders/
resources/views/
routes/
  web.php
  api.php
```

Controllers should remain thin:

```text
HTTP request
  → Form Request validation
  → Authorization policy
  → Application action/service
  → Database transaction
  → Job/event after commit
  → Resource or redirect response
```

Laravel should be the only owner of the cloud PostgreSQL schema and migrations. The .NET desktop project must not maintain a second migration set for the same PostgreSQL tables. The existing EF Core cloud migration is a prototype/reference; production PostgreSQL migrations should live in Laravel `database/migrations` if Laravel is selected as the website owner.

## Presentation upload website

Presentation upload should be owned by the AV System website. The Technite main website can link a speaker to the AV upload page using the event and speaker identifiers, but it should not create a second presentation copy in another R2 folder.

### Scoped upload link

```text
https://av.example.com/upload/{public-link-id}/{secret-token}
```

The link is scoped to one event speaker and stores only a hash of the secret token. It contains an expiry time, active/revoked status, allowed file types, maximum size, and optional upload count. The raw token is never stored in PostgreSQL or logs.

The speaker must not select an event or doctor in the form. Those values come from the signed upload link.

### Upload form

```text
Event:              read-only event title and date
Speaker/Doctor:     read-only speaker name
Presentation title: required or pre-filled from the agenda
File:               required drop zone/file selector
Speaker email:      optional confirmation address
Declaration:        required confirmation of intended file
Upload button
```

Initial formats can include PowerPoint (`.ppt`, `.pptx`), PDF (`.pdf`), and the video formats approved for the hall playback environment. Validation must check extension, detected MIME/content signature, size, and configured video codec. These rules belong in configuration, not in the view.

### Upload states

```text
Ready → Uploading → Received → Validating → Available
                                  ├→ Rejected
                                  └→ Failed (retry available)
```

The page must also display expired/revoked-link states. A successful request returns an upload reference and status, never an R2 credential:

```json
{
  "upload_id": "uuid",
  "presentation_version_id": "uuid",
  "status": "validating",
  "message": "Your presentation was received and is being validated."
}
```

### Recommended upload flow

```mermaid
sequenceDiagram
    participant S as Speaker
    participant W as Laravel Website
    participant DB as PostgreSQL
    participant R2 as Cloudflare R2
    participant Q as Queue Worker
    participant D as Desktop Clients

    S->>W: Open scoped upload link
    W->>DB: Validate token hash, event, speaker, expiry
    DB-->>W: Scope approved
    W-->>S: Render event-scoped upload form
    S->>W: Submit metadata
    W->>DB: Create pending upload/version
    W-->>S: Return upload reference
    W->>Q: Dispatch processing job after commit
    Q->>R2: Store immutable object key
    Q->>Q: Validate MIME, size, malware result, SHA-256
    Q->>DB: Finalize version status and metadata
    Q->>D: Publish new-version notification
    D->>W: Request manifest delta
    W->>R2: Generate short-lived signed GET URL
    R2-->>D: Download presentation
    D->>D: Verify checksum and save local file
    D->>W: Report device file state
    W->>DB: Store synchronization result and audit event
```

For large videos and presentations, Laravel should create a short-lived, single-object R2 presigned `PUT` URL. The browser uploads directly to R2, then calls a finalize endpoint. A queued job verifies the object before PostgreSQL marks the version valid. The browser and desktop app never receive R2 access keys.

Recommended endpoints:

```text
GET  /upload/{publicLink}/{token}
POST /api/upload-links/{publicLink}/uploads/initiate
POST /api/uploads/{upload}/complete
GET  /api/uploads/{upload}
GET  /api/upload-links/{publicLink}/history
POST /api/upload-links/{publicLink}/revoke
POST /api/upload-links/{publicLink}/regenerate
```

The completion endpoint must be idempotent. Retrying the same upload must not create a second presentation version.

### Laravel upload classes

```text
app/Http/Requests/InitiatePresentationUploadRequest.php
app/Http/Requests/CompletePresentationUploadRequest.php
app/Http/Controllers/Api/PresentationUploadController.php
app/Actions/Presentations/InitiateUpload.php
app/Actions/Presentations/FinalizeUpload.php
app/Jobs/ValidatePresentationUpload.php
app/Jobs/FinalizePresentationVersion.php
app/Services/Storage/R2StorageService.php
app/Policies/UploadLinkPolicy.php
app/Events/PresentationVersionAvailable.php
```

### Upload security

- Use high-entropy, scoped, expiring, revocable links.
- Store only token hashes.
- Rate-limit link validation and upload initiation.
- Validate event/speaker scope on every query.
- Validate extension, detected MIME, file size, and video codec.
- Scan files before availability.
- Generate R2 keys from stable IDs, never raw filenames.
- Never overwrite an R2 object key.
- Do not log tokens, signed URLs, or file contents.
- Keep the public upload page separate from the authenticated operator portal.
- Audit the uploader, upload link, presentation version, result, and correlation ID.

## Technite integration and webhooks

The AV website should call the Technite API through a dedicated integration service, not directly from controllers:

```text
app/Domain/Technite/
  TechniteApiClient.php
  TechniteEventImporter.php
  TechniteAgendaMapper.php
  TechniteWebhookVerifier.php
  TechniteSyncService.php
```

Recommended endpoints:

```text
POST /api/integrations/technite/webhooks/events
POST /api/integrations/technite/webhooks/agendas
POST /api/integrations/technite/webhooks/speakers
POST /api/integrations/technite/sync/{externalEventId}
```

Webhook requests should be authenticated, persisted, and acknowledged quickly. A queued job should perform the import, compare source versions, update PostgreSQL, create an audit event, and notify desktop clients. The integration must support signed requests, idempotency keys, retries, source version/order, correlation IDs, raw payload retention, and a visible failed-job workflow.

## Website API groups

```text
/api/v1/auth
/api/v1/events
/api/v1/events/{event}/agenda
/api/v1/events/{event}/speakers
/api/v1/events/{event}/presentations
/api/v1/events/{event}/manifest
/api/v1/events/{event}/readiness
/api/v1/events/{event}/recovery
/api/v1/devices
/api/v1/device-sync
/api/v1/live
/api/v1/audit
/api/v1/integrations/technite
```

The desktop manifest must be limited to the selected event and contain event identity, manifest version, current agenda, speakers, presentation metadata, required files, local overrides, and expiry. Signed R2 URLs are requested separately and are never permanent credentials.

## Website operational safeguards

- Use PostgreSQL transactions for agenda imports, upload finalization, and version promotion.
- Dispatch jobs and notifications after successful commits.
- Use optimistic concurrency checks when multiple operators edit one event.
- Make webhook, upload completion, and device-reporting endpoints idempotent.
- Apply policies to event, hall, device, and speaker scopes.
- Keep R2 credentials server-side only.
- Use queue retries with backoff and a visible failed-jobs workflow.
- Use separate development/staging/production R2 buckets or prefixes.
- Keep all important actions in the append-only audit log.

### Desktop architecture

The desktop application should remain a native Windows .NET application because it must control local files, presentations, podium operation, LAN communication, OBS status, and offline event execution.

```text
AVSystem.Desktop — WPF UI
├── Presentation layer
│   ├── MVVM view models
│   ├── commands and keyboard shortcuts
│   ├── live control board
│   └── readiness/recovery screens
├── Application layer
│   ├── event preparation
│   ├── agenda reconciliation
│   ├── doctor-folder move coordinator
│   ├── presentation preparation/live state
│   ├── timer and cue orchestration
│   └── synchronization orchestration
├── Infrastructure layer
│   ├── Laravel API client
│   ├── R2 signed-URL downloader
│   ├── SQLite repositories
│   ├── local file/package manager
│   ├── LAN transport
│   ├── OBS WebSocket adapter
│   └── Windows process/playback adapters
└── Background services
    ├── synchronization worker
    ├── device heartbeat
    ├── audit queue worker
    ├── local health monitor
    └── recovery/export worker
```

The desktop app should use MVVM. UI code must not directly move folders, call R2, or modify SQLite. Those operations belong to application services so that a doctor-folder move can update the physical path and SQLite in a controlled transaction.

## Recommended technology stack

| Area | Recommendation | Why |
|---|---|---|
| Website/API | Laravel 12.x, PHP 8.3+ | Matches the team's Laravel experience, provides routing, validation, authorization, queues, events, notifications, and database migrations in one productive framework |
| Website UI | Laravel Blade + Livewire | Avoids introducing a separate frontend build for the operational portal while supporting interactive tables, filters, upload progress, and live control screens |
| Real-time updates | Laravel Reverb or another WebSocket-compatible broadcaster | Allows device status, upload notifications, synchronization progress, and live-board updates without polling every screen |
| Cloud database | PostgreSQL | Strong relational constraints, JSON support for raw agenda payloads, concurrent multi-user access, and reliable reporting/querying |
| Cloud migrations | Laravel migrations | One authoritative migration owner for the PostgreSQL database |
| Object storage | Cloudflare R2 through its S3-compatible API | Suitable for large presentation binaries; signed URLs allow temporary scoped upload/download access without exposing credentials |
| Background work | Laravel queues with Redis in production | Keeps file validation, R2 operations, agenda sync, and notifications out of normal web requests |
| Queue monitoring | Laravel Horizon when Redis is selected | Makes retries, failures, throughput, and queue health visible to operators |
| Desktop UI | .NET 8 WPF | Native Windows support, strong data binding and command support, and direct access to Windows processes, files, displays, and devices |
| Desktop UI pattern | MVVM with CommunityToolkit.Mvvm | Keeps the WPF UI testable and separates live-operation behavior from presentation code |
| Desktop local database | SQLite with EF Core SQLite provider | Embedded, serverless, transactional, and appropriate for one event package per laptop |
| Desktop HTTP | `HttpClient` via typed clients | Supports API authentication, retry policies, cancellation, timeouts, and manifest synchronization |
| Desktop file transfer | HTTP range/resume plus checksum verification | Prevents incomplete downloads from becoming available and supports unreliable event networks |
| Local LAN messaging | A versioned authenticated protocol over WebSockets or gRPC | Supports media-server/podium state, heartbeats, commands, and reconnect reconciliation |
| OBS integration | OBS WebSocket adapter | Reads confirmed OBS connection, scene, and program status without making the AV app the production engine |
| Logging | Structured logs with Serilog on desktop and Laravel logging on server | Makes device, event, correlation ID, and failure investigation practical |
| Testing | PHPUnit/Pest for Laravel; xUnit for .NET | Fits each ecosystem and supports domain, integration, synchronization, and state-machine tests |

Laravel queues support multiple backends, including Redis and a relational database. Redis is recommended for production because the system has file processing, device notifications, retries, and live operational work. R2 provides an S3-compatible API and supports short-lived presigned URLs for scoped object access. WPF is appropriate for the Windows-only desktop requirement, while the EF Core SQLite provider is maintained as part of the EF Core project. See the official documentation links below.

### Authentication recommendation

Use the company identity provider as the identity authority. Laravel should validate the external OIDC/OAuth2 identity and map the external subject to `Users.external_subject`. The desktop application should obtain a scoped access token through the agreed company authentication flow and use it only with the AV System API.

Do not store passwords in the AV System database. Do not embed R2 access keys in the desktop application.

### Migration ownership recommendation

Use this ownership rule:

```text
Laravel database/migrations
  → PostgreSQL cloud schema

.NET desktop local migrations
  → SQLite event-package schema
```

The two schemas intentionally differ. PostgreSQL contains shared cloud metadata and audit history. SQLite contains the local event package, local paths, live state, synchronization queue, and offline audit queue.

### Why Laravel is a good fit here

Laravel is a strong choice for the website because it matches your experience and the website is mainly an authenticated operational portal plus integration/API service. It provides the pieces this system needs without requiring a separate PHP API framework:

- database migrations and seeders;
- request validation and authorization policies;
- scheduled synchronization jobs;
- queue workers and retries;
- webhook endpoints;
- file upload workflows;
- event broadcasting;
- API resources and versioned routes;
- Blade/Livewire for the internal control portal.

The desktop app remains .NET because Laravel cannot replace the Windows-native responsibilities: local presentation playback, device process control, local folder movement, offline SQLite operation, LAN supervision, and OBS integration.
