# Timer outputs: implementation and verification

Date: 2026-12-13. This is a scoped development increment, not production sign-off.

## Run locally or on a Podium PC

Build from the repository root:

```powershell
dotnet build AVSystem.sln --no-restore --configuration Debug -p:EnableStaticEventsTestMode=true -p:OutputPath=bin/TimerOutputsVerified/
$env:TECHNITE_EVENTS_PROVIDER = 'Static' # only this shell/process; fictional Events data
& ./src/AVSystem.Desktop/bin/TimerOutputsVerified/AVSystem.Desktop.exe
# On the receiver machine, with the same application deployed:
& ./src/AVSystem.Desktop/bin/TimerOutputsVerified/AVSystem.Desktop.exe --timer-receiver
```

The receiver startup path does not instantiate the timer authority or audio controller.
On the Media Server open Timers & Cues, then Configure timer outputs.

1. Export each device's public CER and exchange these public files offline. Never exchange private keys/PFX files.
2. Pair the other device's public certificate on each machine. Compare displayed SHA-256 fingerprints through a trusted channel before connecting.
3. Set the same event/hall channel. On the Podium choose its explicit LAN bind IP and port, then start the receiver. The safe default is loopback, not all interfaces.
4. On the Media Server connect to `wss://podium-ip:port/timer`. Only the exact paired certificate is trusted in each direction. No Windows Root trust or firewall changes are made. LAN firewall policy must be handled explicitly by the operator/administrator.
5. Receiver: enumerate actual displays, explicitly select physical targets and logical role, confirm isolation, and authorize them. Media Server: select the returned authorized remote targets and apply. For directly attached Media Server outputs, select physical displays and confirm isolation before opening.
6. Do not authorize the only operator screen, mirrored outputs, or a display occupied by a fullscreen presentation. There is no automatic fallback. Changed/disconnected/occupied targets close and need explicit reauthorization.

Multiple selected local displays and multiple paired receiver endpoints are supported by the implementation. These combinations still need real hardware acceptance testing. Device identities persist in the current-user Personal certificate store; trust selections, channel and routing grants are session-only. Existing alarm preferences continue using their existing persistence.

## State and safety

- Media Server remains the sole operational timer authority. Versioned snapshots and acknowledgments exchange approximately every 250 ms, also serving as heartbeats. Receiver estimates use monotonic elapsed time, clamp at zero and show stale status after disconnection/timeout.
- Receiver reconnects/reconciles without issuing timer start/reset commands. Duplicate/outdated state is rejected. Only one authenticated source connection is accepted per listener.
- No presentation automation, remote keyboard/mouse, desktop capture, file transfer or OBS modification endpoints exist in this increment. Presentation/readiness reports explicitly remain unknown.
- Outputs are visual only, non-activating, non-topmost and click-through. Physical/capture isolation is not proven by an acknowledgment or an opened WPF renderer. Audience timer-only output is an explicit assignment, never a fallback for presenter cues.
- Recorded alarms and preview/stop/volume controls remain Media Server-local. Manual cue previews remain operator-only; this increment routes timer-derived cue states.

## Saved verification

- [Final automated regression](regression-verified.trx): 159 passed, 4 pre-existing skipped, 0 failed (163 total), against the final rebuilt artifacts. Includes deterministic timer/replica tests and actual loopback mutual-TLS transport tests. The four skips concern pre-existing unimplemented transfer workflows, not successful timer tests.
- [Native UI results](native-ui-results.json): two actual WPF processes, manual public-CER pairing, synchronized pause/resume/reset, disconnect/stale/reconnect and opt-in display inventory. These run on one machine, not two real LAN devices.
- [Native renderer results](native-renderer-results.json): actual off-desktop WPF rendering, non-activation, flashing/stale/hide; injected topology fixture checks no fallback and explicit reauthorization. Injected display-loss testing is not a physical unplug test.
- [UI harness](Verify-Ui.ps1) and [native probe](NativeProbe/Program.cs) are repeatable development checks. The UI harness launches new source/receiver processes and leaves them running with no physical targets selected.

Historical failed TRX/UI evidence is retained: early TLS failed until Windows certificate key import was corrected, and an early UI picker harness failed before its dialog discovery was fixed. A later native probe exposed an invalid generic Win32 callback; the dedicated delegate correction was rebuilt and the native probe passed afterward. Do not treat these earlier results as current successful evidence.

## Outstanding acceptance work

Only one physical display was detected during this review. No audience/projector output was assigned. Actual two-PC LAN operation, external-screen role mapping, physical unplug/replug, multiple simultaneous outputs, DPI/resolution combinations, fullscreen PowerPoint coexistence and OBS/audience capture isolation require a controlled hardware test. No physical sound listening was performed during this increment. Existing audio code/assets are preserved; this output test is not renewed audio acceptance.

Remote assistance authorization, visible session indicators, local termination and audit persistence remain deferred; there is no remote-control listener to expose. Durable trust enrollment/revocation and routing persistence also remain future hardening work.
