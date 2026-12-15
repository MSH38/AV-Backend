# OBS Timer Sources — Phase 2

The AV System supplies content, not production control. DEC-004 remains unchanged:
the existing Media Server timer is authoritative. OBS operators create, position,
scale, show/hide and route Browser Sources themselves. No OBS scene/source is
created or changed by this feature. Direct WPF outputs and authenticated Podium
delivery remain separate and unchanged.

## Use

1. Open **OBS & Outputs → OBS Timer Sources** and **Start timer sources**.
2. Copy the **Presenter Browser Source URL** or **Audience Browser Source URL**.
3. In OBS, add a Browser Source manually, paste the URL, and set its width/height
   to the corresponding appearance dimensions (default **960 × 320**).
4. Configure each appearance independently, then Apply. Transparency is enabled
   by default. Manrope is bundled; monospace and sans-serif are system alternatives.
5. Operate the existing timer in **Timers & Cues**. No separate timer is started
   by OBS, the content service, opening a URL, or selecting a scene.

The in-app **How to Add the Timer to OBS** guide sits below the Presenter and
Audience appearance settings. Expand it for numbered setup instructions, current
applied source dimensions, recommended OBS options, security notes and nested
troubleshooting. Dimensions update after applying appearance changes; unsaved
edits are not presented as active settings. Expansion is retained while navigating
or resizing the application. No external document or internet access is needed.

Presenter content is private. Do not put its URL/source into audience scenes,
recordings or streams. Audience content is a separate projection: clean digits,
no context/speaker fields, warning/expiry cues, warning palette or flashing.
OBS still owns production presentation and output routing; software cannot prove
capture isolation or prevent unrestricted manual OBS capture of private screens.

Appearance and port choices are session-only. Access keys persist encrypted for
the current Windows user, so URLs remain stable when restarting on the same port.
Startup leaves the service stopped until the operator starts it. Default port
**4460** is separate from OBS WebSocket **4455**. Keep the same port in configured
OBS URLs. A port conflict reports failure without changing the timer.

## State, stale behavior and security

- The UI-owned publisher samples the existing timer every 100 ms. Browser pages
  fetch read-only samples about every 200 ms with one in-flight request. They
  format authoritative seconds; they never run or interpolate a countdown.
- Presenter colors, warning/expiry text and last-minute flash phase come from the
  authoritative reading. Pausing stops flashing. Alarm audio stays on the Media
  Server; neither source contains audio or alarm playback.
- Publisher silence for two seconds marks server state stale. Fetch failure or
  the browser freshness watchdog marks the presenter stale and hides the entire
  audience source, including any solid background. Browser disconnection never
  pauses/resets the authority. AV shutdown closes the content listener, not OBS.
- Bound only to **127.0.0.1**. Pages/assets are local; no CDNs or internet required.
  There is no LAN bind option or firewall change. Only GET routes exist.
- Separate 256-bit bearer capabilities protect `/presenter/state` and
  `/audience/state`. URL fragments carry keys to the page; state fetches use the
  Authorization header. Audience keys cannot access presenter data or vice versa.
  These are not OBS credentials and cannot control timers or production.
- Request logging is disabled; responses are no-store with restrictive CSP,
  no-referrer and origin/host checks. Do not share URLs or log their fragments.
  Keys are DPAPI-protected under current-user local application data.

## Verification

- Final software result: **213 .NET tests passed, four pre-existing skips, zero
  failures**, plus **four JavaScript tests passed**. Native shutdown with the
  service active completed in 567 ms; URLs remained stable across AV restart.
- Native testing found and fixed a synchronous WPF-exit deadlock caused by host
  teardown capturing the desktop synchronization context. Teardown now runs on
  the pool; a non-pumping-context regression and actual normal exit/restart passed.
- Full .NET regression covers the timer mailbox, projections, stale handling,
  scoped authentication, DPAPI persistence, actual loopback HTTP, read-only routes,
  offline font/assets, startup conflict and shutdown isolation, alongside existing
  OBS, Events, timer/audio/flash and Podium transport coverage.
- Run `node --test tests/browser-timer.test.cjs` for the dependency-free renderer
  logic tests. These are DOM simulations, not physical/OBS output acceptance.
- Native WPF verification exercised URL generation, appearance, pause/resume,
  warning/critical/expiry/flash, navigation and stop/start with stable URLs.
- Actual headless Edge rendered both sources, loaded the local font, observed
  presenter warnings/flashing/expiry, and confirmed stale presenter / hidden
  audience behavior when the service stopped. No OBS configuration was changed.
- Actual OBS Browser Source acceptance is recorded below. Physical displays,
  audible alarms and two-PC Podium acceptance remain hardware follow-ups. The
  Phase 1 long-duration private-memory follow-up remains open.

## Actual OBS acceptance — 2026-12-15

Native OBS UI automation configured both scoped Browser Sources and a local
presentation image in **AV Phase 2 Timer Demo - TEMP**. OBS WebSocket verification
used read-only requests only; production changes were made through OBS itself.

- Actual OBS screenshots verified both sources simultaneously, start, pause,
  resume, reset, warning/critical/expiry, presenter flashing and clean audience
  digits. Thirteen sequential screenshot comparisons agreed with the WPF timer
  and authoritative HTTP samples within the sample window plus one second.
  Presenter/audience sequential captures differed by at most one second.
  Capture/OCR windows were 980–1485 ms: these are not precise transport-latency
  measurements or physical-display synchronization guarantees.
- Actual pixels verified presenter flashing (alpha 89/255) while audience alpha
  remained 255; source transparency, audience solid background RGB(16,32,48),
  cyan digits, monospace font and size 120 were verified. OCR could not parse
  slashed-zero monospace digits; visual inspection confirmed 10:00. This was an
  observer limitation, not a confirmed product defect.
- Native positioning/scaling, source visibility, six rapid visibility toggles
  and Browser Source cache refresh passed. Program remained Presentation.
- Stopping the service and normally closing AV produced a stale presenter and
  completely transparent audience, including the configured solid background.
  Restarting AV and explicitly starting its content service recovered both URLs.
  Normal AV exit took 415 ms; saved OBS credentials authenticated again.
- OBS normal shutdown did not stop the authoritative timer (02:00 to 01:57).
  OBS restart automatically reauthenticated within the observed 7.74-second
  check window. Initial captures one second after selecting the demo were not
  OCR-readable; subsequent captures rendered correctly. A running post-warm-up
  check showed WPF 09:58–09:57, presenter 09:58 and audience 09:57. Cold CEF
  first-frame latency was not precisely measured and is not claimed as passed.
- Final regression: **213 .NET passed, four existing skips, zero failures;
  four JavaScript passed, zero failures**. No additional product defect was
  confirmed in this resumed session; no speculative production fix was made.
- Listener was verified on 127.0.0.1:4460. Assets/font and authenticated state
  traffic are local, with no browser audio implementation. Physical internet
  disconnection and audible duplicate-alarm listening were not performed.
- No physical timer output was assigned and no Podium was paired. Those output
  comparisons, physical audience isolation, and acoustic acceptance remain
  pending; software transport/renderer coverage does not substitute for them.

Final native inspection left both applications running, Program and Preview
**Presentation**, Studio Mode enabled, recording/streaming inactive, and timer
**10:00 READY**. The demo scene remains available but inactive. Appearance was
restored to transparent defaults. No Phase 2 Git integration was performed.

Actual composition, expiry, stale-state, custom-appearance and native-window
captures were retained in the local acceptance evidence directory under
`testing/obs-phase2/actual-obs/`. These screenshots and raw diagnostics are not
part of the product commit. Failed observer attempts are retained locally rather
than rewritten as passes. No credentials, machine-specific settings, diagnostic
binaries or redundant captures belong in the scoped product commit.


Integration commit: `feat(obs): add authoritative timer browser sources and in-app setup guide`.

Phase 1 commit `2a7d9df` remains preserved. The approved Phase 2 implementation
including the in-app setup guide is integrated into local main as a scoped commit.
This final integration is local only; it does not approve Phase 3.

### Setup guide verification

The desktop build completed with zero warnings/errors. Twelve focused .NET
timer-content tests and four JavaScript renderer tests passed. Native WPF
verification confirmed all fourteen numbered instructions, nested troubleshooting,
both Copy URL buttons, dynamic applied dimensions (including ignoring unsaved
edits), readable 800 px and 1250 px layouts, and retained expansion after resizing
and navigation. The inspection instance did not start a competing content service
or interrupt the operator's existing paused timer.


## Remaining acceptance follow-ups

- Physical WPF timer displays and actual monitor/output routing require hardware
  acceptance; no assigned physical display was available during software tests.
- Paired two-PC Podium delivery and presentation coexistence require the actual
  Podium, network and presentation hardware. Existing authenticated delivery is
  preserved, not replaced by OBS.
- Audible alarm playback, absence of duplicated audible alarms and private/audience
  production routing isolation require operator verification on the target setup.
- Network-disconnected operation and OBS cold Browser Source first-frame timing
  remain explicit follow-ups; local assets and loopback-only serving are verified.
- Long-duration memory monitoring remains open: compare managed heap, private
  bytes, working set, allocation/GC behavior, thread/handle counts and warm-up
  versus steady-state trends. Existing soak evidence is retained; memory growth
  alone is not proof of a leak. No forced garbage collection workaround is used.

Finalization reuses the existing actual OBS acceptance evidence rather than
repeating the full manual test sequence. Diagnostics, screenshots, credentials,
access tokens, binaries and machine-specific configuration are excluded from Git.

Final original-checkout validation: solution build passed with zero warnings and
zero errors; 213 .NET tests passed with four existing skips and zero failures;
four JavaScript tests passed with zero failures. The full suites ran once for
this final integration. Existing actual OBS evidence was reused.
