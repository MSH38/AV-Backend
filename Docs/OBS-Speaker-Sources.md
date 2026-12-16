# OBS Phase 3 � Dynamic Speaker Information

Scope authorized 2026-12-16 under DEC-003. OBS remains the sole production controller; DEC-004 and all timer/Podium behavior are unchanged. This authorization does not resume unrelated development.

## Operation

In **OBS & Outputs**, start the existing loopback timer content service. In **Dynamic Speaker Information**, load events, choose an event, optionally filter by speaker, and select a lecture. Inspect **Selected**, then explicitly **Publish speaker**. Browsing or navigating never republishes. **Clear speaker** removes the complete public source, including an opaque background.

Copy the public speaker URL into an OBS Browser Source manually. Use the applied dimensions shown beside the scaled live published preview. Appearance controls configure dimensions, font size, colors, transparency, visible fields, language and auto/LTR/RTL direction. Expand the in-app setup guide for instructions and troubleshooting. Language does not translate supplied content. Manrope is bundled; Windows fonts provide Arabic fallback offline.

The source includes only the selected public speaker name, title, affiliation, specialty, lecture title and session title where supplied. Missing fields are omitted; no affiliation, specialty or title is inferred from names. Optional public speaker metadata extends existing in-process catalog models, not cloud schemas or migrations. Static Events mode remains gated and fictional; live Events/Agenda integrations are not implemented. The speaker picker reuses catalog talk/session relationships without changing the global active event or timer selection.

## Security and lifecycle

`/speaker/state` requires its own independent 256-bit read-only bearer capability, protected with current-user DPAPI in a separate local sidecar. Existing timer keys/URLs are preserved. The page uses a URL fragment then Authorization headers, removes its fragment from browser history and renders strings with textContent, not HTML. Timer capabilities do not authorize speaker state, nor vice versa. Hidden fields are removed from the HTTP projection, not just CSS-hidden. No catalog IDs, operator records, file paths, private notes or credentials are projected.

The existing service enforces numeric loopback binding, host/origin checks, GET-only requests, no request logging, no-store and restrictive CSP. Fonts/assets and state traffic are local. There are no OBS mutation, timer-control, remote-input or audio endpoints.

The UI heartbeat expires after two seconds. Server stale state, fetch errors, a browser watchdog, Clear and service stop hide the entire source. Service stop/restart clears publication; process restart starts unpublished. Appearance, browsing and publication are session-only; the public source capability persists. Browser Sources never start timers or switch scenes.

## Verification

Focused .NET verification: 38 passed, zero failures/skips (speaker projection/publication, Arabic metadata, freshness, independent capabilities, HTTP restrictions, existing timer content and Events regressions). JavaScript: five passed, zero failures (speaker renderer plus existing timer renderer). Desktop static-provider build: zero warnings/errors.

Native WPF checks exercised event/lecture selection, explicit Publish, browsing without republishing, Clear, Copy URL, navigation retention and safe stop/restart clearing against authenticated HTTP state. Actual headless Edge rendered the published lower-third from the loopback service. A native-discovered interaction with active-event shell reconstruction was fixed by isolating speaker browsing from global event activation.

Initial implementation verification did not include OBS/CEF. The later native OBS acceptance below supersedes that limitation. Physical routing/capture isolation and projector acceptance remain pending; existing Phase 1/2 hardware and memory follow-ups are unchanged.

## Expanded static Phase 3 fixtures

The existing gated provider now supplies 16 fictional speakers across the same two conferences, five conference days, four event-scoped halls, ten scientific sessions and twenty lectures. IDs retain the `TEST-EVT-001` / `TEST-EVT-002` prefixes and deterministic day/hall/session/talk/speaker suffixes. Each session has explicit chairperson and moderator speaker IDs. Talks retain their primary speaker relationship and may additionally reference co-speakers; the Phase 3 speaker filter includes both and publishes only the explicitly selected participant.

Testing examples in conference 001: speaker 02 has Arabic name/title/affiliation/specialty; speakers 05/06 have long names; speaker 08 lacks all optional metadata; talks 08/09 have long English/Arabic titles; talk 02 has multiple speakers. Speaker 01 participates across sessions/days. All institutions and identities are fictional. No real API/database integration is introduced. Compile-time and runtime opt-ins and the TEST DATA notice are unchanged.

Fixture update verification: 28 focused Events/speaker tests passed; desktop build passed without warnings/errors. Native selection/publication verified Arabic metadata through the authenticated public endpoint. Actual OBS acceptance was subsequently performed as recorded below.

## Actual OBS Phase 3 acceptance — 2026-12-16

OBS 33.0.3 was located through its Start Menu shortcut and WOW6432Node uninstall record, launched, and operated through its native UI. The prior claim that OBS was unavailable reflected incomplete installation discovery, not an absent installation. The existing Phase 2 native UI helpers, read-only ObsProbe, test presentation and temporary demo scene were reused. No new test framework or production-control endpoint was introduced.

- Configured a temporary Browser Source through native properties with the public speaker URL and 1200 × 300 dimensions. Native transform controls positioned the lower third beside the audience timer over the existing test presentation. Private presenter sources were hidden during public composition checks. Program remained Presentation; Studio Mode stayed enabled; neither recording nor streaming was started.
- Actual scene screenshots demonstrate English, Arabic with correctly shaped RTL text, and the long-name co-speaker Alexandra for Portable Diagnostics. The co-speaker is not its primary speaker. Published HTTP fields matched the intended public participant.
- Switching speaker/lecture without Publish left actual OBS source screenshots pixel-identical (SHA-256 comparison). Explicit Publish changed the visible speaker. The native OBS URL remained identical through speaker changes and application restart; it was not repeatedly replaced.
- Actual PNG alpha analysis covered every pixel: transparent content alpha range 0–255; opaque content 255–255; Clear 0–0; stale/service-stop 0–0, including the formerly opaque background. Clear and republish were also demonstrated on the corrected build.
- Native testing found and fixed a retained-shared-lecture selection defect: changing co-speaker could retain the same lecture object without firing its SelectionChanged event. The speaker-filter handler now refreshes Selected explicitly; Published still changes only with Publish. Native retesting verified the previously failing primary-to-co-speaker switch.
- Full suites ran once: **219 .NET passed, four pre-existing transfer-workflow skips, zero failures; five JavaScript passed, zero failures**. This run preceded the narrow WPF selection fix; the corrected build subsequently passed with zero warnings/errors and the failing interaction passed native retesting. The complete suites were not rerun.
- Some isolated GetSourceScreenshot captures showed incomplete text while actual scene composition screenshots showed complete content. Those isolated captures were not substituted for composition evidence or classified as a confirmed renderer defect.

Restoration was verified with read-only before/after inventories: original Program and Preview, Studio Mode, four original demo sources, visibility, positions/scales/rotation/crops all match. The temporary speaker source was removed through OBS's native interface. Original source URLs were not changed. Recording/streaming remained inactive. Both OBS and the corrected AV application were left running; no commit/push or next-phase work occurred.

Actual screenshots: [English](../testing/obs-phase3/actual-obs/english-composition.png), [Arabic](../testing/obs-phase3/actual-obs/arabic-composition.png), [co-speaker / long name](../testing/obs-phase3/actual-obs/cospeaker-long-name-composition.png), [Clear](../testing/obs-phase3/actual-obs/cleared-composition.png), [stale](../testing/obs-phase3/actual-obs/stale-composition.png). Machine-local acceptance captures/inventories are evidence, not product source. Physical routing and audience capture isolation still require target-hardware acceptance.

## Final regression and integration — 2026-12-16

Final regression after the co-speaker fix and diff cleanup: **219 .NET tests passed, four pre-existing transfer-workflow skips, zero failures; five JavaScript tests passed, zero failures**. Solution build completed with zero warnings/errors. The first finalization attempt exposed a test-only wall-clock freshness race under full-suite load; the HTTP authentication fixture now uses its existing controlled clock, while production stale behavior and deterministic freshness tests remain unchanged. Incidental encoding damage in baseline UI strings and Arabic test literals was corrected before the passing final run.

The reviewed product scope contains only source, automated tests, this portable acceptance record, and a Git ignore rule retaining machine-local Phase 3 captures/diagnostics outside version control. No credentials, bearer values, DPAPI files, screenshots, diagnostics, binaries or generated results are included. Prior actual OBS evidence was reused without repeating the completed manual sequence; the verified restored production state was not changed during finalization. Integration targets local main only; pushing and next-phase development remain unauthorized.

### Pending hardware acceptance

- Actual two-PC Podium/LAN delivery and presentation coexistence.
- Physical timer displays/projectors, manual role mapping, hotplug/no fallback, multiple outputs, DPI/resolution combinations and fullscreen PowerPoint coexistence.
- Physical audience/capture routing isolation and audible alarm/no-duplication checks on the target production setup.
- Physically internet-disconnected operation. Existing loopback serving and bundled assets are verified, not a substitute for this setup check.

Existing long-duration private-memory and OBS cold Browser Source first-frame timing follow-ups remain open; this increment makes no new claim of hardware or soak acceptance. Refer to [timer output acceptance](../testing/timer-outputs/README.md) and [Phase 2 follow-ups](OBS-Timer-Sources.md#remaining-acceptance-follow-ups).
