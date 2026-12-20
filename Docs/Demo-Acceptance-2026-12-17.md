# Demo Mode UI/UX Acceptance — 2026-12-17

## Coverage matrix

| Area | Agent-driven native UI result | Automated result |
|---|---|---|
| Overview/events/agenda/speakers/presentations/AV Operator | Existing D3/D4 demo workflow retained; navigation inspected | Existing focused demo tests pass |
| Users & Roles | Navigation, four tabs, user creation, deactivation/reactivation, role selector, validation observed | 3 focused demo tests pass |
| Settings | Navigation, invalid API validation observed; category panels and save control present | Settings validation/persistence test passes |
| Devices | Simulated search filtered to Podium A; Authenticated devices tab exposed discovery, pairing, telemetry, viewing and control entry points | Simulated filter/isolation test passes |
| Timers / OBS / outputs | Preserved; no production OBS action performed | Full suite pass |
| Persistence / reset / security | Service-boundary persistence, permission checks, and last-admin protection pass | Full suite pass |
| Live Control / Synchronization / Readiness / Recovery | New native Demo Mode operational surfaces navigated with UI Automation; local-only boundaries visible | Covered by final build and regression |
| Events / Agenda | Two conferences rendered; second conference selected through native UIA and related agenda data refreshed | 4 focused Demo tests; final UIA pass | `demo-Events.png`, `demo-Agenda.png` |
| Overview | Calculated statistics, current/upcoming lectures, demo workflow actions and activity data visible | UIA pass | `demo-Overview.png` |
| Presentations / Speakers | Relational presentation/version/readiness rows and fictional speaker profiles visible | UIA pass | `demo-Presentations.png`, `demo-Speakers.png` |
| Devices / Users & Roles / Settings | Simulated devices, administration records, settings categories and demo boundary visible | Existing UIA acceptance retained | `demo-Devices.png`, `demo-Users---Roles.png`, `demo-Settings.png` |
| Timers & Cues / OBS & Outputs | Existing functional surfaces opened; no fabricated hardware/OBS success | UIA navigation pass | `demo-Timers---Cues.png`, `demo-OBS---Outputs.png` |
| Audit Log / Recovery | Activity history and local recovery boundary visible | UIA pass | `demo-Audit-Log.png`, `demo-Recovery.png` |

## Final checks

- Previous baseline regression: **243 passed, 4 skipped, 0 failed**.
- .NET final regression after conference selection integration: **244 passed, 4 skipped, 0 failed**.
- OBS reconciliation race: failed once only in the parallel full-suite run; the test passed in isolation and on the final full-suite rerun. No product or test change was required.
- Lovable frontend: **13 passed, 0 failed** after restoring the existing setup import path.
- Production and gated builds: **0 warnings/errors**.
- WPF Demo Mode is running; native window was resized and captured at 1366×768 and 1920×1080.

## Defect register

- **P2 fixed:** native Devices cards collapsed to one column and duplicated their title at wide sizes. Fixed with constrained three-column layout and corrected card body.
- **P1 fixed:** persisted demo administration caused a WPF startup deadlock because the UI thread synchronously waited on async file I/O. Initialization is now non-blocking; restart persistence was verified through the actual Users and Settings pages.
- **P2 fixed:** Settings now has native Cancel/revert behavior; Events day/hall selectors now filter the agenda instead of being decorative.
- **P2 remaining:** native controls are not pixel-identical to Lovable tables/dialogs; the demo user editor remains inline because the reference page has no equivalent modal.
- **BLOCKED:** 125%/150% Windows DPI and Arabic RTL were not available for physical acceptance. Cross-PC hardware and real remote operations were not exercised. OBS production publish was intentionally not invoked.

## Newly completed native UI observations

- Actual UIA user creation, existing-user edit, deactivation, reactivation, and restart persistence passed.
- Actual Settings invalid URL validation, Cancel/revert, Save feedback, and restart persistence passed.
- Actual Devices simulated search and Authenticated devices tab entry passed.
- Actual AV Operator assignment updated Presentations and Activity Log; timer Start/Pause/Reset passed.
- OBS Outputs was opened and read-only speaker/configuration controls were inspected; no production publish/connect was performed.
- Startup after persisted demo state was verified with a fresh process; the prior UI-thread deadlock is resolved.
- Live Control, Synchronization, Readiness, and Recovery were each opened through actual UI Automation after the rebuilt application launch; each rendered its Demo/Test Data boundary and local-only actions.
- Every implemented navigation page was opened with native UI Automation against the gated Demo build; no page was blank or unexplained. Fifteen page screenshots were captured as `demo-*.png`.
- Events now exposes both static conferences. Selecting `TEST-EVT-002` through UI Automation displayed the Healthcare Technology Forum and refreshed its related catalog.
- Users & Roles visual defect fixed: replaced the oversized ListBox/editor-first layout with a Lovable-aligned compact notice, tab row, and operator table; native editing remains available below the table.
- Shared table styling updated to use Lovable spacing, muted headers, subtle separators, hover/selection colors, secondary operator text, and status badges. Fresh comparison capture: `wpf-users-lovable-aligned.png`.
- Strict visible-layout correction: removed the non-Lovable always-visible create/edit user form from Users & Roles. Demo administration services and tests remain intact; acceptance-test identities and audit records were removed from local Demo state.
- Rendering root cause fixed: WPF requested non-existent weighted font family names, causing fallback rendering. Mapped each weight to the bundled TTF family names, declared PerMonitorV2 DPI, enabled Display text formatting/Fixed hinting/ClearType/layout rounding, and set the 1366×768 reference window baseline. Evidence: `wpf-users-fontfix-1366.png` and `wpf-users-final-1366.png` against `lovable-users-1366.png`.
- Users follow-up: body text now uses medium weight and the operator table stretches to the full content width. Evidence: `wpf-users-wide-font-final.png`.
- Measured Lovable at 1366×768: sidebar 224.4px, header 66px, main padding 30px, table 1078px wide, header row 41.5px, body rows 67.5px, body 11px/400, operator name 11px/700, status 10px/650. WPF now uses the same 66px shell header, stretch table behavior, and medium inherited table weight to compensate for native rasterization while retaining stronger operator/status styles.

## Evidence

Paired screenshots are stored beside this report as `lovable-*` and `wpf-*` PNGs; page acceptance screenshots are `demo-*.png`. The corrected Users screenshot is `wpf-users-after.png`. No commit or push was performed.
