param([int]$ExistingPid=0)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class MockCapture {
[StructLayout(LayoutKind.Sequential)]public struct RECT{public int L,T,R,B;}
[DllImport("user32.dll")]public static extern bool GetClientRect(IntPtr h,out RECT r);
[DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
[DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")]public static extern bool ShowWindow(IntPtr h,int command);
[StructLayout(LayoutKind.Sequential)]public struct POINT{public int X,Y;}
[DllImport("user32.dll")]public static extern bool ClientToScreen(IntPtr h,ref POINT p);
[DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
}
'@
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../src/AVSystem.Desktop/bin/EventsStatic/AVSystem.Desktop.exe'))
$env:TECHNITE_EVENTS_PROVIDER='Static'
$app=if($ExistingPid){Get-Process -Id $ExistingPid}else{Start-Process $exe -WorkingDirectory (Split-Path $exe) -PassThru}
Remove-Item Env:TECHNITE_EVENTS_PROVIDER
foreach($i in 1..60){Start-Sleep -Milliseconds 200;$app.Refresh();if($app.MainWindowHandle -ne [IntPtr]::Zero){break}}
$root=[System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
$results=[Collections.Generic.List[object]]::new()
function Nodes{ @($root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)) }
function Find($name,$type=$null){Nodes | Where-Object {$_.Current.Name -eq $name -and (!$type -or $_.Current.ControlType.ProgrammaticName -eq "ControlType.$type")} | Select-Object -First 1}
function Click($name){$b=Find $name 'Button';if(!$b){throw "Missing $name"};$b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 450}
function Assert($condition,$message){if(!$condition){throw $message}}
function Texts{(Nodes | ForEach-Object {$_.Current.Name}) -join "`n"}
function Check($name,[scriptblock]$action){Write-Output "Testing: $name";try{&$action;$results.Add(@{test=$name;passed=$true})}catch{$results.Add(@{test=$name;passed=$false;error=$_.Exception.Message})};$results | ConvertTo-Json -Depth 5 | Set-Content "$PSScriptRoot/native-progress.json"}
function Search($text){(Find 'Event search').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($text);Click 'Search events'}
function Open($id){
 $row=Nodes | Where-Object {$_.Current.ControlType -eq [System.Windows.Automation.ControlType]::DataItem -and $_.Current.Name.Contains($id)} | Select-Object -First 1
 if(!$row){throw "No event row $id"}
 $row.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();Click 'Open Event'
}
function Combo($name,$item){
 (Find $name 'ComboBox').GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand();Start-Sleep -Milliseconds 200
 $condition=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$app.Id)
 $windows=[System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children,$condition)
 $choice=$windows | ForEach-Object {$_.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem))} | Where-Object {$_.Current.Name -like "*$item*" -and @($_.GetSupportedPatterns() | Where-Object ProgrammaticName -eq 'SelectionItemPatternIdentifiers.Pattern').Count -gt 0} | Select-Object -First 1
 if(!$choice){throw "No choice $item"};$choice.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();Start-Sleep -Milliseconds 350
}
function Capture($name){
 [void][MockCapture]::ShowWindow($app.MainWindowHandle,9);[void][MockCapture]::SetForegroundWindow($app.MainWindowHandle);Start-Sleep -Milliseconds 700
 $n=@(Nodes | ForEach-Object {@{name=$_.Current.Name;type=$_.Current.ControlType.ProgrammaticName;enabled=$_.Current.IsEnabled}})
 $n | ConvertTo-Json -Depth 5 | Set-Content "$PSScriptRoot/$name-uia.json"
 $r=[MockCapture+RECT]::new();[void][MockCapture]::GetClientRect($app.MainWindowHandle,[ref]$r)
 $bmp=[Drawing.Bitmap]::new($r.R,$r.B);$g=[Drawing.Graphics]::FromImage($bmp)
 try{
  $point=[MockCapture+POINT]::new();[void][MockCapture]::ClientToScreen($app.MainWindowHandle,[ref]$point)
  if([MockCapture]::GetForegroundWindow() -ne $app.MainWindowHandle){"Foreground ownership not established; screenshot rejected" | Set-Content "$PSScriptRoot/$name-capture-blocked.txt";return}
  $g.CopyFromScreen($point.X,$point.Y,0,0,$bmp.Size);$bmp.Save("$PSScriptRoot/$name.png")
 }finally{$g.Dispose();$bmp.Dispose()}
}
Click 'Events'
Check 'Exactly two test rows and no operational claims' {
 Assert ((Nodes | Where-Object {$_.Current.ControlType -eq [System.Windows.Automation.ControlType]::DataItem}).Count -eq 2) 'Expected two rows'
 Assert ((Texts).Contains('TEST DATA')) 'No test notice'
 Assert (!(Find 'Online') -and !(Find 'Offline')) 'Network simulation leaked'
};Capture 'list'
Check 'Search by ID' {Search '001';Assert ((Nodes | Where-Object {$_.Current.ControlType -eq [System.Windows.Automation.ControlType]::DataItem}).Count -eq 1) 'Search not applied'}
Check 'Empty search' {Search 'not-found';Assert ((Texts).Contains('No test events match')) 'Empty state missing'}
Search ''
Check 'Status filter empty and reset' {Combo 'Event status filter' 'Completed';Assert ((Texts).Contains('No test events match')) 'Status not applied';Combo 'Event status filter' 'All'}
Check 'Open Event 1' {Open 'TEST-EVT-001';Assert ((Texts) -match 'Event details.*Technite Medical') 'Details missing'};Capture 'event1'
Check 'Day hall session filters' {
 Combo 'Catalog day' 'Day 2*';Combo 'Catalog hall' 'Main Hall';Combo 'Catalog session' 'Care Pathways'
 Assert ((Texts).Contains('Talks: 2.')) 'Expected two scoped talks'
}
Check 'Talk selection shows schedule' {
 $list=Find 'Catalog talks';$items=$list.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem))
 $items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();Start-Sleep -Milliseconds 300
 Assert ((Texts).Contains('Logical presentations: 1')) 'Talk summary missing'
};Capture 'talk'
Check 'Switch Event 2 without previous event details' {Open 'TEST-EVT-002';Assert ((Texts) -match 'Event details.*Technite Healthcare') 'Event2 not opened';Assert (!(Texts).Contains('Dr. Lina Farouk')) 'Event1 speaker leaked'};Capture 'event2'
Check 'Multiple logical presentations' {
 $list=Find 'Catalog talks';$items=$list.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem))
 $items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();Start-Sleep -Milliseconds 250
 Assert ((Texts).Contains('Logical presentations: 2')) 'Multiple presentations missing'
}
Check 'Session with no presentations' {
 Combo 'Catalog day' 'Day 2*';Combo 'Catalog hall' 'Workshop Hall';Combo 'Catalog session' 'Discussion without Slides'
 $list=Find 'Catalog talks';$items=$list.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem))
 $items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();Start-Sleep -Milliseconds 250
 Assert ((Texts).Contains('Logical presentations: 0')) 'Missing presentation summary incorrect'
}
Check 'Navigation retains active event' {Click 'Overview';Assert ((Texts).Contains('TEST-EVT-002')) 'Active context lost';Click 'Events';Assert ((Texts) -match 'Event details.*Technite Healthcare') 'Details lost'}
Check 'Refresh re-queries static provider' {Click 'Refresh test events';Assert ((Texts).Contains('Static provider refreshes: 1')) 'Refresh not counted'}
Capture 'final'
@{pid=$app.Id;path=$app.Path;assemblies=@($app.Modules | Where-Object ModuleName -like 'AVSystem.*' | ForEach-Object {@{path=$_.FileName;sha256=(Get-FileHash $_.FileName).Hash}});tests=$results} | ConvertTo-Json -Depth 8 | Tee-Object "$PSScriptRoot/native-results.json"
if(@($results | Where-Object {!$_.passed}).Count){exit 1}
