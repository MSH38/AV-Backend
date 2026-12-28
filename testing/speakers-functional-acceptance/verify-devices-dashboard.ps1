param([Parameter(Mandatory)][int]$ProcessId)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$process = Get-Process -Id $ProcessId
if ($process.Path -notlike '*Devices-Demo-Final\AVSystem.Desktop.exe') { throw 'Expected the corrected gated Demo build.' }
$root = [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
if ($root.Current.ItemStatus -notlike 'Mode=Gated Static Demo;*') { throw 'Demo runtime gate was not active.' }

function Find-Control($property, $value) {
    $condition = [Windows.Automation.PropertyCondition]::new($property, $value)
    $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
}
function Find-Name($name) { Find-Control ([Windows.Automation.AutomationElement]::NameProperty) $name }
function Click-Native($name, $id) {
    $arguments = @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'actual-mouse.ps1'), '-ProcessId', $ProcessId)
    if ($id) { $arguments += @('-Id', $id) } else { $arguments += @('-Name', $name) }
    & powershell @arguments | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Native click failed: $name $id" }
}

Click-Native 'Devices'
Click-Native 'Refresh health'
$search = (Find-Name ('Search device, hostname or IP' + [char]0x2026)).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
try {
    $search.SetValue('192.168.10.20')
    if (!(Find-Name 'Podium Laptop') -or (Find-Name 'AV Control Laptop')) { throw 'IP filtering failed.' }
    $search.SetValue('TECHNITE-AV01')
    if (!(Find-Name 'AV Control Laptop') -or (Find-Name 'Podium Laptop')) { throw 'Hostname filtering failed.' }
    $search.SetValue('not-an-existing-device')
    if (!(Find-Name 'No matching devices.')) { throw 'No-results state missing.' }
}
finally { $search.SetValue('') }

Click-Native '' 'DeviceDiagnostics:DEV-MS-001'
if (!(Find-Name 'Hide diagnostics') -or !(Find-Name 'Fictional Demo device. No authenticated heartbeat, telemetry or file readiness is reported.')) {
    throw 'Diagnostics are not visible or their simulation disclosure is missing.'
}
Click-Native '' 'DeviceDiagnostics:DEV-MS-001'
if (Find-Name 'Hide diagnostics') { throw 'Diagnostics did not collapse.' }
if (!(Find-Name '3 simulated devices') -or (Find-Name 'Connected')) { throw 'Unexpected authenticated state in the visual fixture.' }
Write-Output 'PASS: native navigation, refresh, diagnostics expand/collapse, IP/hostname/no-results search and simulation disclosure.'
