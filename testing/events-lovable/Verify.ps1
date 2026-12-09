$ErrorActionPreference='Stop'
# Reuse the previously exercised native helpers, without replaying historical tests.
$qaEvidenceRoot=$PSScriptRoot
$helpers=Get-Content (Join-Path $PSScriptRoot '../events-static/Native-Test.ps1') -Raw
$prefix=($helpers.Substring(0,$helpers.IndexOf("`nClick 'Events'")) -replace '(?m)^param\([^\r\n]*\)\r?\n','').Replace('$PSScriptRoot','$qaEvidenceRoot').Replace('bin/EventsStatic/','bin/EventsLovable/')
$ExistingPid=0
Invoke-Expression $prefix
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class EventsDpi { [DllImport("user32.dll")]public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c); }
'@
[void][EventsDpi]::SetThreadDpiAwarenessContext([IntPtr](-4))
& (Join-Path $qaEvidenceRoot 'Capture-Fitted.ps1') -TargetPid $app.Id
function Capture($name) {
 $nodes=@(Nodes | ForEach-Object {@{name=$_.Current.Name;type=$_.Current.ControlType.ProgrammaticName;enabled=$_.Current.IsEnabled}})
 $nodes | ConvertTo-Json -Depth 5 | Set-Content "$qaEvidenceRoot/$name-uia.json"
 & (Join-Path $qaEvidenceRoot 'Capture-Fitted.ps1') -TargetPid $app.Id
 Copy-Item -LiteralPath "$qaEvidenceRoot/native-final.png" -Destination "$qaEvidenceRoot/$name.png"
}
Click 'Events'
Check 'Two catalog rows and truthful safety label' {
 Assert ((Nodes | Where-Object {$_.Current.ControlType -eq [System.Windows.Automation.ControlType]::DataItem}).Count -eq 2) 'Two rows required'
 Assert ((Texts).Contains('TEST DATA')) 'No safety label'; Assert (!(Find 'Online')) 'False connectivity'
 Assert (!(Find 'Create event' 'Button').Current.IsEnabled) 'Creation must remain unavailable'
}
Capture 'list'
Check 'Name/ID search and empty state' { Search '001'; Assert (!(Find 'Open TEST-EVT-002' 'Button')) 'Search leaked event2'; Search 'missing'; Assert ((Texts).Contains('No results found')) 'Empty state absent'; Search '' }
Check 'Status filtering' { Combo 'Event status filter' 'Completed'; Assert ((Texts).Contains('No results found')) 'Status ignored'; Combo 'Event status filter' 'All statuses' }
Check 'Open first event and source detail layout' {Click 'Open TEST-EVT-001';Assert ((Texts).Contains('Preparation workflow')) 'No workflow panel';Assert ((Texts).Contains('Event summary')) 'No summary';Assert ((Texts).Contains('Technite Medical Innovation Summit 2027')) 'Wrong event'}
Capture 'details'
Check 'Day hall session navigation remains functional' {Click 'Event details Agenda';Combo 'Catalog day' 'Day 2*';Combo 'Catalog hall' 'Main Hall';Combo 'Catalog session' 'Care Pathways';Assert ((Texts).Contains('Talks: 2.')) 'Filtering failed'}
Check 'Talk schedule and presentation summary' {
 $list=Find 'Catalog talks' 'List';$items=$list.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem))
 $items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();Start-Sleep -Milliseconds 300
 Assert ((Texts).Contains('Logical presentations: 1')) 'Talk summary missing';Assert ((Texts).Contains('Africa/Cairo')) 'Schedule timezone missing'
}
Check 'Switch event without data leakage' {Click 'Back to events';Click 'Open TEST-EVT-002';Click 'Event details Agenda';Assert (!(Texts).Contains('Dr. Lina Farouk')) 'Old speaker leaked';Assert ((Texts).Contains('Technite Healthcare Technology Forum 2027')) 'Wrong event'}
Check 'Multiple presentations' {
 $list=Find 'Catalog talks' 'List';$items=$list.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem))
 $items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();Start-Sleep -Milliseconds 300;Assert ((Texts).Contains('Logical presentations: 2')) 'Multiple presentations missing'
}
Check 'No-presentation session' {
 Combo 'Catalog day' 'Day 2*';Combo 'Catalog hall' 'Workshop Hall';Combo 'Catalog session' 'Discussion without Slides'
 $list=Find 'Catalog talks' 'List';$items=$list.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem))
 $items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();Start-Sleep -Milliseconds 300;Assert ((Texts).Contains('Logical presentations: 0')) 'Incorrect presentation count'
}
Check 'Context retention and refresh' {Click 'Overview';Click 'Events';Assert ((Texts).Contains('Technite Healthcare Technology Forum 2027')) 'Context lost';Click 'Back to events';Click 'Refresh test events';Assert ((Texts).Contains('Static provider refreshes: 1')) 'No refresh call'}
Capture 'final'
@{pid=$app.Id;path=$app.Path;utc=[DateTime]::UtcNow;tests=$results;assemblies=@($app.Modules | Where-Object ModuleName -like 'AVSystem.*' | ForEach-Object {@{path=$_.FileName;hash=(Get-FileHash $_.FileName).Hash}})} | ConvertTo-Json -Depth 7 | Tee-Object "$PSScriptRoot/native-results.json"
if(@($results | Where-Object {!$_.passed}).Count){exit 1}
