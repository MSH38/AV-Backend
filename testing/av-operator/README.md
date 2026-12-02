# AV Operator initial implementation verification

## Delivered scope

The first increment implements module read models, scoped assignment checks, talk/day/hall/search/status filtering, selected-version verification rules, an unavailable provider and five native WPF screen structures. No authenticated source, upload, network transfer, durable transfer journal or reconciliation implementation is connected. File selection does not initiate a transfer. Transfer execution is disabled.

The [module assessment and contracts](../../Docs/AV-Operator-Module.md) distinguish approved requirements, proposed in-process contracts and blocking decisions. Existing EF entities/migrations, event packages and folder services are unchanged. No package dependency, database reset, data deletion, deployment or Git commit was performed.

## Files added and modified

| File | Purpose |
|---|---|
| [OperatorContracts.cs](../../src/AVSystem.Core/AvOperator/OperatorContracts.cs) | Talk/target/version observations, scoped capabilities, provisional identity distinction, workspace and transfer interfaces |
| [OperatorRules.cs](../../src/AVSystem.Core/AvOperator/OperatorRules.cs) | Exact operator/workstation/event/hall preflight checks and filtering |
| [OperatorWorkspace.cs](../../src/AVSystem.Core/AvOperator/OperatorWorkspace.cs) | Framework-independent notifying application read model, fail-closed refresh and history filtering |
| [UnavailableAvOperatorServices.cs](../../src/AVSystem.Infrastructure/AvOperator/UnavailableAvOperatorServices.cs) | Explicit unavailable source and rejected transfer start; no fixtures or external side effects |
| [AvOperatorViewModel.cs](../../src/AVSystem.Desktop/ViewModels/AvOperatorViewModel.cs) | File/route/talk selection and disabled dispatch boundary |
| [AvOperatorView.cs](../../src/AVSystem.Desktop/Views/AvOperatorView.cs) | Five native WPF tabs with empty/unavailable tables and shared filters |
| [ShellViewModel.cs](../../src/AVSystem.Desktop/ViewModels/ShellViewModel.cs) | Added AV Operator destination and workspace reference |
| [MainWindow.xaml.cs](../../src/AVSystem.Desktop/MainWindow.xaml.cs) | Explicit unavailable-service composition |
| [LovableShell.cs](../../src/AVSystem.Desktop/LovableShell.cs) | Module route/icon and module-only unauthenticated context; suppress legacy demo badges only on this page |
| [AvOperatorTests.cs](../../tests/AVSystem.Core.Tests/AvOperatorTests.cs) | Rule, filtering, availability and evidence tests; four clearly blocked integration scenarios |
| [AV-Operator-Module.md](../../Docs/AV-Operator-Module.md) | Assessment, requirements, contracts, schema gaps, safety rules and acceptance matrix |
| This directory | Native smoke script, TRX results, executable manifest and actual client screenshot |

The Overview implementation and other page behaviors are not redesigned. Adding the navigation entry necessarily extends the sidebar's scrollable content. No files were deleted.

## Build and automated results

- Final solution build: `dotnet build AVSystem.sln --no-restore -p:OutputPath=bin/AvOperatorFinal/` — zero warnings, zero errors.
- .NET runner: VSTest, xUnit 2.5.3, SDK 11.0.100, net8.0; no MTP configuration found.
- [Initial module increment](./domain-increment.trx): 16 passed, 4 skipped, 0 failed.
- [Final regression](./final-regression.trx): 21 passed, 4 skipped, 0 failed. This is 18 module test cases plus the three existing cases, one of which is an empty template test.
- Four skipped scenarios explicitly cover Cloud end-to-end verification, offline LAN/interruption/retry, reconnection reconciliation and persisted history after restart. They are not represented as working features.
- Editor diagnostics reported no errors; `git diff --check` passed. Git reports an LF/CRLF conversion advisory for the existing shell view-model file, not a build warning.

Tests cover hybrid assignments, separate operators/devices/halls, repeated speakers across talks/days, search/missing/unknown filters, independent device/version/hash/size/timestamp evidence, explicit version selection, stale versus stored file evidence, least privilege, provisional identity distinction, scoped history, and provider failure/availability. They do not authenticate a real device or prove that bytes were transferred.

## Native verification

[Native results](./native-results.json) record 11 passing UI Automation checks, executable path, process ID, DLL timestamp and SHA-256. Checks cover original Overview/Events navigation, module entry, five tabs, unavailable identity/assignments, disabled selectors/transfer dispatch, and refresh behavior. No upload/file picker was executed in these checks.

The actual final WPF executable is `src/AVSystem.Desktop/bin/AvOperatorFinal/AVSystem.Desktop.exe`. The captured process was PID 32560; this identifier is evidence of this run, not a permanent application setting. Only that repository desktop instance was left running after verification.

[Screenshot metadata](./workspace.json): 1360 × 820 client pixels, 96 DPI, 100% scaling. Windows title bar/borders are excluded. This is an implementation screenshot, not an independent reference baseline or a claim of pixel-perfect conformance.

![Actual AV Operator workspace with unavailable services](./workspace.png)

## Remaining work

Real authorized assignment/talk data, full target selection, complete-manifest readiness aggregates, upcoming-talk thresholds, upload/version persistence, transport progress/retries, secure LAN enrollment, provisional reconciliation and durable attributed history are blocked by the contracts listed in the module note. No placeholder data is presented as production state. General deployment/identity/folder-placement decisions from the prior reconciliation remain unresolved.

## Reproduction

Build the solution into the final output above. Run the executable, then `powershell.exe -NoProfile -File testing/av-operator/native-smoke.ps1`. The script targets that exact executable path and writes its result manifest. `dotnet test tests/AVSystem.Core.Tests/AVSystem.Core.Tests.csproj --no-restore --logger "trx;LogFileName=final-regression.trx" --results-directory testing/av-operator` reproduces the regression results.
