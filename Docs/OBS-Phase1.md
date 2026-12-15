# OBS Phase 1 — accepted read-only monitoring

Software acceptance approved by the project owner on 2026-12-15.
OBS remains the sole production controller; DEC-004 keeps timer authority on the
Media Server. Direct WPF timer outputs and authenticated Podium delivery are unchanged.

## Operation

Enable authenticated OBS WebSocket 5.x in OBS manually. In OBS & Outputs, enter
host/IP and port (default 127.0.0.1:4455), enter the password in the masked field,
optionally remember it, then Test Connection or Connect. Startup loads settings
but waits for Connect. Remembered credentials use current-user Windows DPAPI;
endpoint metadata and ciphertext live under the current user's local application
data, not the repository. Disconnecting or closing AV never stops OBS production.

The adapter has a closed read-request allowlist. It discovers capabilities and
observes program/preview, scenes/items/visibility, Studio Mode, input volume/mute,
recording/streaming, monitor inventory and performance. One receive pump handles
responses and events; reads are serialized. Statistics refresh every five seconds,
full reconciliation every sixty seconds and after structural changes. Generation
and connection-epoch checks protect observed state from stale baseline responses.
Connection loss clears operational values; reconnect rereads OBS without changing it.
There is no video preview, production editor or output-control API in AV.

## Accepted evidence

- Complete automated suite: **201 passed, four existing skips, zero failures**.
- Actual OBS authentication, event-driven scene/source/audio/status synchronization,
  normal OBS restart recovery, AV restart, secure saved-credential reuse, navigation,
  Overview accuracy and independent timer operation were exercised.
- Sampled Preview UI observation differences: 75.6 and 77.9 ms. These include
  accessibility timing and are not exact WebSocket latency.
- Event counters advanced during preview/source actions while reconciliation counts
  stayed fixed, confirming push updates rather than inventory polling alone.
- Original production state was restored after authorized native UI tests.

Raw machine-specific captures, profiling tools, binaries, credentials, settings,
screenshots and repetitive test results are intentionally excluded from the commit.
Portable protocol/security/regression coverage is in the automated test project.
The four skips are pre-existing transfer/durability workflows, not OBS passes.

## Follow-up boundaries

Physical outputs/capture isolation, audible alarms, external display hotplug,
actual two-PC Podium delivery and live Events require separate hardware/service
acceptance. A completed 3,620-second run showed bounded managed heap but did not
prove a private-memory plateau; retain long-duration memory follow-up, without
forced production GC or unnecessary repeated hour-long soaks.

OBS remains essential through at least the first three development phases.
Next integration supplies authoritative local timer content to OBS; operators
retain positioning, visibility, scenes and physical output control. A replacement
production engine is not approved. Advanced OBS editing stays in OBS.
