# Timers & Cues — local Phase 1

## Scope and ownership

The prior Timers route was a placeholder; the Overview countdown is an unrelated demo.
AV Operator still uses `UnavailableAvOperatorServices`: no verified Podium, Media
Server, LAN or OBS command adapter exists. This increment adds a local timer only.

`ShellViewModel` owns one `TimerWorkspace` for the desktop session. Recreated views
share that authority. `PresentationTimer` uses injected `TimeProvider` timestamps,
not UI ticks or UTC. UI polling only renders current elapsed time. All commands are
serialized on the WPF dispatcher; this is not a distributed/multi-process authority.

States: Ready -> Running -> Paused -> Running; expiry clamps elapsed to duration,
remaining to zero, and enters Expired. Reset returns any state to Ready. Start and
Resume do not restart Expired. A second Start while Running does not reset time.
No automatic playback, talk switching, file operations, network or output commands.

Default cues: Normal above 300 seconds (green); Warning at <=300 (amber);
Critical at <=60 (red); Expired at zero (red, TIME IS UP). Labels accompany colors.
Duration and thresholds can be edited while Ready or Expired, not Running/Paused.
Manual cue overrides affect only the operator preview and can be cleared; timer
state is unchanged. Start, Reset and context changes clear the manual preview.

Context identity is event ID + talk ID, not title. An Events selection changes
timer context immediately, stops/resets the old countdown and never starts a new
one. Initial talk duration comes from the selected catalog talk. Missing/cleared
talk uses a manual event context; missing event uses local manual context. Settings
are remembered per context in memory. Returning to a context restores settings,
not a previously running countdown. Unrelated catalog refresh does not reset time.

## Safety and limitations

- Presenter Cue Delivery remains Unavailable, and delivered is always false.
- No presenter-facing window or overlay is created. No projector/OBS changes.
- Display isolation has NOT been verified. Operator desktop mirroring/capture must
  be managed operationally; this software does not prevent screen capture.
- No event package/database writes or migrations. State/settings are lost on exit.
- No authentication, remote delivery acknowledgment, audit persistence, or process
  singleton/lease. The timer is local to this application session, not the podium.
- The Overview demonstration timer remains separate and is not the timer authority.
- Windows sleep/crash recovery and multi-device coordination are deferred.

## Reproduction

Build in a separate Debug output directory (no Release/default gate changes):

```powershell
dotnet build AVSystem.sln --no-restore --configuration Debug -p:EnableStaticEventsTestMode=true -p:OutputPath=bin/TimersPhase1/
dotnet test tests/AVSystem.Core.Tests/AVSystem.Core.Tests.csproj --no-build --no-restore -p:OutputPath=bin/TimersPhase1/ --filter FullyQualifiedName~PresentationTimerTests --logger "trx;LogFileName=timer-unit.trx" --results-directory testing/timers-phase1
dotnet test tests/AVSystem.Core.Tests/AVSystem.Core.Tests.csproj --no-build --no-restore -p:OutputPath=bin/TimersPhase1/ --logger "trx;LogFileName=regression.trx" --results-directory testing/timers-phase1
powershell -NoProfile -ExecutionPolicy Bypass -File testing/timers-phase1/Verify.ps1
```

The native harness starts the exact `bin/TimersPhase1/AVSystem.Desktop.exe`, sets
Static only in its child process environment, and scopes UI Automation to its PID.
It uses fictional Events only to exercise context changes; no API is contacted.
The harness leaves its app running. It does not modify existing instances.

## Automated evidence

20 timer cases passed, no failures/skips. Full suite: 123 total, 119 passed,
0 failed, 4 pre-existing operational integration skips. See the saved TRX files.
Build completed with zero warnings/errors. Unit cases cover fractional pause,
resume, reset, repeated commands, boundary values, custom thresholds, elapsed
time without render polling, no negative time, context reset/settings retention,
no automatic start/switch, and no delivered assertion.

The initial native run had four harness failures: a label was selected instead of
the Edit control, and Windows PowerShell decoded a non-ASCII literal incorrectly.
Those results remain in `native-initial-results.json`; later results are separate
in `native-results.json`. Do not interpret the initial run as successful.

Final native run: 8 groups passed, 0 failed, PID 38392. Controls, custom thresholds,
expiry, invalid input, context selection, navigation, minimize/restore and 600/1280
pixel outer-window widths were exercised. Native screenshots for Normal, Warning,
Critical and Expired previews were captured from this process and visually inspected.
Manual-preview screenshots verify operator rendering, not presenter delivery.

## Phase 2 recommendations (not implemented)

Agree isolated presenter-output routing and authorization; verify capture/mirroring
boundaries on real equipment. Then add authenticated command delivery with state
versions/idempotency and independent acknowledgments, podium authority/leases,
durable event-local timer/audit state and explicit restart/sleep recovery policy.
Do not enable audience or OBS cues merely because the local timer works.
