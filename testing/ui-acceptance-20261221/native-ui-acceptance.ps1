$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$process = Get-Process AVSystem.Desktop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $process) { throw 'AVSystem.Desktop is not running.' }
$results = [System.Collections.Generic.List[object]]::new()

function Get-Root() {
    $current = Get-Process AVSystem.Desktop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
    return [System.Windows.Automation.AutomationElement]::FromHandle($current.MainWindowHandle)
}

function Find-Element([string]$name, [System.Windows.Automation.ControlType]$type) {
    $root = Get-Root
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
    return @($all | Where-Object { $_.Current.ControlType -eq $type } | Select-Object -First 1)
}

function Invoke-Button([string]$name) {
    $button = Find-Element $name ([System.Windows.Automation.ControlType]::Button)
    if (-not $button) { throw "Button not found: $name" }
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 650
}

function Assert-Text([string]$name) {
    if (-not (Find-Element $name ([System.Windows.Automation.ControlType]::Text))) {
        throw "Text not found: $name"
    }
}

function Assert-TextContains([string]$name) {
    $root = Get-Root
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Text)
    $texts = @($root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition) | ForEach-Object { $_.Current.Name })
    if (-not ($texts | Where-Object { $_ -like "*$name*" })) { throw "Text containing '$name' not found" }
}

function Set-Value([string]$name, [string]$value) {
    $element = Find-Element $name ([System.Windows.Automation.ControlType]::Edit)
    if (-not $element) { throw "Editable control not found: $name" }
    $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
    Start-Sleep -Milliseconds 450
}

function Check([string]$name, [scriptblock]$body) {
    try { & $body; $results.Add([pscustomobject]@{ test = $name; passed = $true; details = 'Observed state transition' }) }
    catch { $results.Add([pscustomobject]@{ test = $name; passed = $false; details = $_.Exception.Message }) }
}

Check 'Overview startup and Demo disclosure' {
    Invoke-Button 'Overview'
    Start-Sleep -Seconds 1
    Assert-TextContains 'Overview'
    Assert-TextContains 'Egypt Innovation Summit 2026'
}

Check 'Approved shell has no extra AV Operator navigation or Demo tab' {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, 'AV Operator')
    $buttons = @($root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition) |
        Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button })
    if ($buttons) {
        throw 'AV Operator remains a visible approved-shell control.'
    }
}

Check 'Lovable reference speaker data is rendered' {
    Invoke-Button 'Speakers'
    Assert-Text 'Dr. Ahmed Hassan'
    Assert-Text 'Sarah Mitchell'
    Assert-Text 'James Wilson'
}

Check 'Presentation tab renders the aligned Demo records' {
    Invoke-Button 'Presentations'
    Assert-TextContains 'Presentation records'
}

Check 'Events search filters the table data' {
    Invoke-Button 'Events'
    Set-Value 'Event search' 'Healthcare'
    Assert-Text 'Healthcare Leaders Forum'
    Assert-Text '1 events'
}

Check 'Event detail tabs render their selected workspace' {
    Invoke-Button 'Events'
    $buttonCondition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Button)
    $allButtons = (Get-Root).FindAll([System.Windows.Automation.TreeScope]::Descendants, $buttonCondition)
    $open = @($allButtons | Where-Object { $_.Current.Name -like 'Open EVT-*' } | Select-Object -First 1)
    if (-not $open) { throw 'No static event row was available to open.' }
    $open[0].GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 650
    foreach ($tab in @('Summary','Agenda','Speakers','Presentations','Devices','Readiness','Recovery','Audit')) {
        Invoke-Button ("Event details " + $tab)
        Assert-TextContains $tab
    }
}

Check 'Dialogs open and close through actual controls' {
    Invoke-Button 'Notifications'
    Assert-Text 'Notification center'
    Invoke-Button 'Close'
    Invoke-Button 'Help'
    Assert-Text 'Technite operations help'
    Invoke-Button 'Close'
}

Check 'Sidebar collapse state changes' {
    Invoke-Button 'Collapse sidebar'
    if (-not (Find-Element 'Expand sidebar' ([System.Windows.Automation.ControlType]::Button))) { throw 'Sidebar did not collapse.' }
    Invoke-Button 'Expand sidebar'
}

Check 'All approved navigation pages render a non-empty page surface' {
    foreach ($page in @('Overview','Events','Live Control','Agenda','Presentations','Speakers','Devices','Synchronization','Readiness','OBS & Outputs','Timers & Cues','Recovery','Audit Log','Users & Roles','Settings')) {
        Invoke-Button $page
        $texts = @((Get-Root).FindAll([System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name } | Where-Object { $_ })
        if ($texts.Count -lt 8) { throw "$page rendered too few accessible text nodes ($($texts.Count))." }
    }
}

Invoke-Button 'Overview'
$output = $results | ConvertTo-Json -Depth 4
$output | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'native-ui-acceptance.json') -Encoding UTF8
$results | Format-Table -AutoSize
if (@($results | Where-Object { -not $_.passed }).Count) { exit 1 }
