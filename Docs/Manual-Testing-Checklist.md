# Current application manual testing checklist

Prepared: 2026-12-02 by inspection of the current WPF composition, shell, AV Operator views/read models, persistence services and existing verification evidence.

**Execution status: Not run in this documentation increment. All cases below await manual execution.** Source inspection establishes expected behavior, not manual acceptance or visual conformance. DEC-003 remains active after checklist preparation and after testing until explicit authorization to resume development.

## Classification

- **Fully implemented and operational:** the narrowly named local interaction is wired; this does not imply a working backend or a fresh manual pass.
- **Partially implemented:** rules/services or part of a workflow exist, but the end-user workflow is incomplete.
- **UI only:** rendered demonstrations/placeholders, including local simulations with no operational effect.
- **Not implemented:** no connected operational implementation exists.

| Feature | Classification | Actual boundary |
|---|---|---|
| Native WPF shell, page routing, sidebar collapse, scrolling and dialog dismissal | Fully implemented and operational | Local UI interactions only; manual regression pending. |
| Embedded Technite branding, Manrope fonts and icons | UI only | Assets render in the native shell; independent visual accuracy is not established by this checklist. |
| Overview dashboard | UI only | Event, speakers, live/prepared labels, counts, verification, health, OBS, outputs, alerts and activity are hardcoded demonstrations. |
| Navbar hall selector, Online/Offline toggle, timer controls | UI only | Change in-memory demo state; no hall assignment, network detection, transfer queue or real timer/playback integration. |
| Overview links and navbar event navigation | Fully implemented and operational | Navigate to routes; destination business workflows are placeholders. |
| Events, Live Control, Agenda, Presentations, Speakers | UI only | Heading and descriptive placeholder, not an event list, playback or content management workflow. |
| Devices, Synchronization, Readiness, OBS & Outputs, Timers & Cues | UI only | Heading and descriptive placeholder; no device registration, sync, checks, OBS or timer service. |
| Recovery, Audit Log, Users & Roles, Settings | UI only | Heading and descriptive placeholder; no export/restore, durable audit viewer, identity administration or settings editor. |
| AV Operator five-tab workspace and unavailable-state handling | Partially implemented | Real native structures and fail-closed refresh, but unavailable provider supplies no operational rows. |
| AV Operator assignment, talk/day/hall filtering and verification rules | Partially implemented | In-process rules exist; real multi-hall authorization and populated filtering cannot be exercised with current provider. |
| AV Operator local file picker | Fully implemented and operational | Selects an existing file path only; does not read/validate/upload the presentation. |
| AV Operator route choice | UI only | Auto, Cloud and DirectLan selection; no routing engine. |
| Company login, authenticated assignment API and device enrollment | Not implemented | No authenticated adapter is connected. |
| Cloud/R2 upload, LAN delivery, resume/retry and provisional reconciliation | Not implemented | Transfer start is disabled; no transport is connected. |
| Durable transfer history and receiver verification | Not implemented | Typed history/evidence models are not persisted transfer records or authenticated receipts. |
| Local event-package creation and doctor-folder move | Partially implemented | Infrastructure services exist but have no desktop entry point; move lacks live-file/crash-recovery safeguards. Do not invoke during this manual UI pass. |
| PostgreSQL/SQLite entity and migration foundation | Partially implemented | Models/migrations exist; not proof of production deployment or integrated offline operation. No migrations/database writes permitted here. |
| Talk-to-presentation ownership under DEC-002 | Not implemented | Approved design, not current end-to-end relationship. |
| Offline synchronized playback, protected default promotion and live-file enforcement | Not implemented | Requirements/rules do not constitute a working playback/protection subsystem. |

## Test setup and evidence

1. Use the **native Windows desktop application**, not the shared Lovable browser page. Do not rebuild, install dependencies, run migrations or enable any service for this pass.
2. Inspected running instance on 2026-12-02: PID **32560**, executable [AVSystem.Desktop.exe](../src/AVSystem.Desktop/bin/AvOperatorFinal/AVSystem.Desktop.exe). PID is historical and must be rechecked by the tester. Identify the window by its process path, not only its title. Do not start a second instance if the correct one is running.
3. Existing build evidence: [native manifest](../testing/av-operator/native-results.json), DLL modified **2026-12-02 12:51:55.5572196 UTC**. Record current executable path, PID, DLL timestamp/hash, Windows version and actual scaling before execution. If the artifact is missing or differs, stop and request direction instead of rebuilding under the hold.
4. Baseline: 100% display scaling, 1360 x 820 **client area** (title bar/borders excluded). The window declares 1376 x 859 outer dimensions; decorations vary. Record actual client dimensions rather than assuming they match. Smaller-window checks below are usability tests, not pixel comparisons.
5. Use an existing, non-sensitive sample file for file-picker checks. Do not create a fixture, modify its contents or use production data. Cancel if no suitable file is available.
6. Record each case as Pass / Fail / Blocked / Not run with actual result, build identity and evidence. A missing integration is Blocked/Not implemented, not a passing end-to-end test. Do not edit source or databases to make data-dependent tests possible.
7. No fresh screenshot comparison, automated test run, process restart or UI exercise was performed while preparing this document. Existing evidence is historical, not this manual run.

## A. Shell and navigation

| ID | Exact manual steps | Expected result |
|---|---|---|
| M01 | Bring the verified native instance to the foreground. If necessary, select Overview. | Native window remains responsive; Control Room Overview appears with sidebar, navbar, event strip and dashboard cards. Existing demo data is not live operational evidence. |
| M02 | At baseline size, inspect sidebar logo and wordmark, navbar icons and page text; scroll through Overview. | Embedded branding/fonts/icons render without missing-asset boxes. Record thin/glitched text, clipping and alignment as defects; do not claim pixel-perfect fidelity. |
| M03 | Click Collapse sidebar; hover several navigation icons; click Expand sidebar at baseline width. | Sidebar switches to compact icons with title tooltips and back to labelled navigation. Expanded width is 226 DIPs at baseline; collapsed width is 72. Active route remains highlighted. |
| M04 | Scroll the sidebar independently to the bottom and open AV Operator; then scroll back and open Overview. | AV Operator remains reachable; workspace changes routes without crashing. Sidebar scroll and main-content scroll are separate. |
| M05 | Visit every destination in the route table below, returning to Overview between groups. | Matching heading/breadcrumb and active item appear. All routes except Overview and AV Operator contain only heading/description placeholders. Navigation does not implement the advertised business workflow. |
| M06 | Reduce the window to approximately 1000 DIPs wide, then 720 DIPs or less, staying within the 480 x 500 minimum; scroll and restore baseline. | Current code auto-compacts the sidebar at <=1000 DIPs and changes layout at <=720. UI should remain navigable; record inaccessible controls, overlapping text or lost state. Navbar is inside the content scroller, not fixed during main scrolling. |
| M07 | Use Tab/Shift+Tab and Enter/Space on navigation, a dialog close button and AV Operator controls. | Reachable controls respond, disabled controls cannot dispatch. Record focus/accessibility issues; comprehensive accessibility conformance is not established. |

### Route inventory for M05

| Sidebar item | Expected page heading | Available business content |
|---|---|---|
| Overview | Control Room Overview | Demo dashboard |
| Events | Events | Placeholder |
| Live Control | Live Control | Placeholder |
| Agenda | Agenda | Placeholder |
| Presentations | Presentations | Placeholder |
| Speakers | Speakers | Placeholder |
| Devices | Devices | Placeholder |
| Synchronization | Synchronization | Placeholder |
| Readiness | Readiness | Placeholder |
| OBS & Outputs | OBS & Outputs | Placeholder |
| Timers & Cues | Timers & Cues | Placeholder |
| Recovery | Recovery | Placeholder |
| Audit Log | Audit Log | Placeholder |
| Users & Roles | Users & Roles | Placeholder |
| Settings | Settings | Placeholder |
| AV Operator | AV Operator workspace | Five tabs, unavailable data source |

## B. Overview demo interactions — not operational tests

| ID | Exact manual steps | Expected result |
|---|---|---|
| M08 | Click the navbar event name, return to Overview, then click Event details. | Each opens the Events placeholder, not an event picker or API request. |
| M09 | At baseline width, open the hall menu; choose Hall B, then Hall C, then Grand Ballroom. | Displayed demo hall updates in relevant sidebar/navbar/Overview labels. This changes no authorized assignment, database or physical target. |
| M10 | Click Online, inspect Overview, then click Offline to restore Online. | Toggle changes demo connectivity labels/counts and shows/removes the offline banner. No actual network probing, synchronization or queued transfer occurs; banner wording is not evidence of those features. |
| M11 | Open Notifications, Help, navbar User profile and sidebar Operator profile one at a time. Dismiss using close, Escape and outside-overlay click across separate openings. | Local overlay opens and dismisses without navigation loss. Contents are demonstration text, not real notifications/login/profile retrieval. Focus should return to the prior control. |
| M12 | Click Readiness check, Open live control, Podium view and Remote assist, returning to Overview after each. | Readiness check opens Readiness; the other three open Live Control. No actual readiness check, podium view or remote-assistance session begins. |
| M13 | Click Close presentation; read and dismiss the overlay. | A warning dialog opens. There is no confirmation action wired to real playback and no presentation process closes. Demo LIVE card remains. |
| M14 | Observe timer for at least 10 seconds. Note displayed value; click minus one minute, plus one minute, Pause, Resume and stop-square. | No automatic countdown exists. Minus subtracts 60 seconds with a zero floor; plus adds 60. Pause/Resume changes badge/button state; stop sets paused without resetting seconds. No external timer/podium command occurs. Initial value is 12:34 only in a fresh shell; an existing instance may differ. |
| M15 | Open View agenda, Timer settings, Device health View all, OBS Details, Output details, each alert row and View audit log, returning each time. | Destinations: Agenda; Timers & Cues; Devices; OBS & Outputs; OBS & Outputs; Synchronization for checksum alert; Agenda for agenda alert; Audit Log. All are placeholders. |
| M16 | Inspect device/OBS/output/status cards and recent activity after demo interactions. | Values are static or demo-toggle-driven; they must not be recorded as device enrollment, OBS connectivity, checksum execution, playback success or durable audit evidence. |

## C. AV Operator safe increment

| ID | Exact manual steps | Expected result |
|---|---|---|
| M17 | Open AV Operator and inspect shared sidebar/navbar context. | Shows Not authenticated / Services unavailable; no hall authorized or operator role loaded. Demo profile access is disabled and synchronization/readiness demo badges are suppressed on this module. |
| M18 | Open Event and hall selection. Attempt to use Conference, Day and Halls. | Controls are disabled. All-authorized/all-assigned labels may appear, but there are no real events, halls or targets. Empty does not mean no missing presentations. |
| M19 | Click Refresh assignments several times, then navigate away and back. | Refresh returns an unavailable message and no operational rows. No fabricated login, assignment, success, readiness or history appears. Fast provider completion may make the transient loading state imperceptible. |
| M20 | Open Presentations. Enter a speaker/title search; select each status filter: All, Missing, UploadedNotVerified, VerifiedFiles and Failures. Clear search and restore All. | Inputs accept changes; table remains empty because no provider is connected. This tests control binding only, not populated search, assignment isolation or checksum correctness. |
| M21 | Open Upload and transfer. Inspect Talk and target, and change route through Auto, Cloud and DirectLan. | Talk selector is disabled, no authorized target selected, route selection changes only in-memory choice. Version/progress/retry text remains unavailable. |
| M22 | Click Select local file; cancel. Reopen and select the existing non-sensitive sample file. Reopen and cancel again. | Cancel leaves the previous path unchanged; successful selection shows its path. No file validation, copy, upload, version creation, playback or transfer starts. |
| M23 | With a file path selected and each route selected in turn, attempt Start upload / transfer. | Start remains disabled and cannot dispatch. Selecting a file or route must not bypass the unavailable boundary. |
| M24 | Open Podium readiness and Upload and transfer history; horizontally scroll tables if needed. | Both tables are empty. Counts are explicitly unavailable; no Healthy/Ready, received bytes or attributed durable history is fabricated. Internal table scrolling is acceptable; record unreachable columns. |
| M25 | Switch among all five tabs, revisit Overview/Events, then return to AV Operator and refresh. | No crash; real operational data remains unavailable. Overview demo labels may reappear outside the module by design; do not interpret them as persisted authentication. |

## D. Explicitly blocked operational tests

Do not simulate success, seed databases, invoke package services or call speculative endpoints to complete these cases.

| ID | Workflow that cannot currently be manually accepted | Why blocked / future expected result |
|---|---|---|
| B01 | Sign in and assign one operator to multiple halls | No identity/assignment provider; future server and receiver must reject cross-scope operations. |
| B02 | Repeated speaker across days/talks and multiple presentations per talk | No authoritative talk provider or DEC-002 relationship implementation. |
| B03 | Cloud upload and R2 validation | No upload adapter; future finalized immutable metadata must precede availability. |
| B04 | LAN delivery, interruption/resume, retry and target verification | No authenticated sender/receiver; future success needs exact device/version/hash/size receipt. |
| B05 | Offline operation and provisional reconciliation | No offline grants, durable journal or reconciliation service. Demo Offline toggle is not this test. |
| B06 | Restart and recover transfer/audit history | No durable transfer/audit provider. Ordinary UI memory is not durable history. |
| B07 | Protect an open/prepared/live presentation during upload/promotion | No integrated playback/protection subsystem; demo labels are not actual file protection. |
| B08 | Create an event package or move doctor folders from desktop | No UI entry point; service invocation would write SQLite/files and is excluded from this pass. |
| B09 | Agenda synchronization, overrides, checksums and real readiness | No connected manifest/sync/readiness engine. |
| B10 | Real OBS/outputs, remote assistance, timer cues and recovery | Placeholder routes/demo cards, no connected integrations. |
| B11 | Production schema/deployment or migration acceptance | No production inspection authorized; DEC-001 prohibits modifying existing migrations/databases. |

## Results and sign-off

For each ID record: **Not run / Pass / Fail / Blocked**, actual result, reproduction details and evidence reference. Suggested execution record fields:

| Test ID | Result | Actual result / defect | Evidence | Tester / UTC time |
|---|---|---|---|---|
| (one row per case) | Not run | | | |

Readiness means the checklist is ready to execute, not that the application is production-ready. Manual sign-off requires execution of M01-M25, explicit recording of blocked B01-B11, and review of defects/limitations. Do not call unimplemented workflows passed. If a safe action fails, record it and stop that case; do not repair or rebuild during the hold.

After manual review, obtain explicit project-owner authorization before any fix, integration or feature development. No checklist outcome automatically lifts [DEC-003](Architecture-Decisions.md#dec-003--implementation-hold).

## Source and historical evidence

- [Application composition](../src/AVSystem.Desktop/MainWindow.xaml.cs), [shell controls and demos](../src/AVSystem.Desktop/LovableShell.cs), [route definitions](../src/AVSystem.Desktop/ViewModels/ShellViewModel.cs)
- [AV Operator screens](../src/AVSystem.Desktop/Views/AvOperatorView.cs), [file picker and disabled dispatch](../src/AVSystem.Desktop/ViewModels/AvOperatorViewModel.cs), [unavailable provider](../src/AVSystem.Infrastructure/AvOperator/UnavailableAvOperatorServices.cs)
- [Workspace/filter lifecycle](../src/AVSystem.Core/AvOperator/OperatorWorkspace.cs), [scope rules](../src/AVSystem.Core/AvOperator/OperatorRules.cs), [verification models](../src/AVSystem.Core/AvOperator/OperatorContracts.cs)
- [Local package service](../src/AVSystem.Infrastructure/Persistence/Local/EventPackageService.cs), [folder move service](../src/AVSystem.Infrastructure/Persistence/Local/DoctorFolderMoveService.cs)
- [Earlier verification report](../testing/av-operator/README.md), [TRX](../testing/av-operator/final-regression.trx), [native UI checks](../testing/av-operator/native-results.json)
