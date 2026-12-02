$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$exe = Join-Path $repo 'src/AVSystem.Desktop/bin/AvOperatorFinal/AVSystem.Desktop.exe'
$process = Get-Process AVSystem.Desktop | Where-Object {$_.Path -eq $exe} | Select-Object -First 1
if (!$process -or !$process.MainWindowHandle) { throw 'AV Operator build is not running' }
$root = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
$results = [Collections.Generic.List[object]]::new()
function Find([string]$name, $type) {
    $condition = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)
    return $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition) | Where-Object {$_.Current.ControlType -eq $type} | Select-Object -First 1
}
function Invoke([string]$name) {
    $item = Find $name ([System.Windows.Automation.ControlType]::Button)
    if (!$item) { throw "Missing button: $name" }
    $item.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 350
}
function TextExists([string]$name) {
    if (!(Find $name ([System.Windows.Automation.ControlType]::Text))) { throw "Missing text: $name" }
}
function Check([string]$name,[scriptblock]$body) {
    try { & $body; $results.Add([pscustomobject]@{test=$name;passed=$true;details='Native UI assertion passed'}) }
    catch { $results.Add([pscustomobject]@{test=$name;passed=$false;details=$_.Exception.Message}) }
}
Check 'Overview remains accessible' { Invoke 'Overview'; TextExists 'Control Room Overview' }
Check 'AV Operator navigation opens real workspace' { Invoke 'AV Operator'; TextExists 'AV Operator workspace' }
Check 'Module context never claims a demo event or authenticated operator' {
    TextExists 'Not authenticated'; TextExists 'Assignments unavailable'
    if (Find 'Egypt Innovation Summit 2026' ([System.Windows.Automation.ControlType]::Text)) { throw 'Demo event leaked into operator workspace' }
    if (Find 'Mohamed Ali' ([System.Windows.Automation.ControlType]::Text)) { throw 'Demo identity leaked into operator workspace' }
}
Check 'Unauthorized assignment selectors are disabled' {
    foreach ($name in 'Authorized event','Event day') {
        $selector = Find $name ([System.Windows.Automation.ControlType]::ComboBox)
        if (!$selector -or $selector.Current.IsEnabled) { throw "Selector not fail-closed: $name" }
    }
}
foreach ($tabName in 'Presentations','Upload and transfer','Podium readiness','Upload and transfer history','Event and hall selection') {
    Check "Screen opens: $tabName" {
        $tab = Find $tabName ([System.Windows.Automation.ControlType]::TabItem)
        if (!$tab) { throw "Missing screen: $tabName" }
        $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds 200
        if ($tabName -eq 'Upload and transfer') {
            $start = Find 'Start upload / transfer' ([System.Windows.Automation.ControlType]::Button)
            if (!$start -or $start.Current.IsEnabled) { throw 'Unimplemented transfer is not disabled' }
            $route = Find 'Transfer method' ([System.Windows.Automation.ControlType]::ComboBox)
            if (!$route) { throw 'Transfer route selector missing' }
        }
    }
}
Check 'Refresh retains honest unavailable state' { Invoke 'Refresh assignments'; TextExists 'AV Operator workspace' }
Check 'Events placeholder and Overview navigation still work' {
    Invoke 'Events'; TextExists 'Search and open an event from the AV System API.'
    Invoke 'Overview'; TextExists 'Control Room Overview'
    Invoke 'AV Operator'
}
$manifest = [ordered]@{
    executable=$process.Path; processId=$process.Id; startedUtc=$process.StartTime.ToUniversalTime().ToString('o')
    dllModifiedUtc=(Get-Item -LiteralPath ([IO.Path]::ChangeExtension($exe,'.dll'))).LastWriteTimeUtc.ToString('o')
    dllSha256=(Get-FileHash -LiteralPath ([IO.Path]::ChangeExtension($exe,'.dll')) -Algorithm SHA256).Hash
    checks=@($results)
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'native-results.json') -Encoding UTF8
$results | Format-Table -AutoSize
if ($results.Where({!$_.passed}).Count) { exit 1 }
