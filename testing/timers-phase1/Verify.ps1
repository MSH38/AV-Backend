$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class TimerWindow {
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
 [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int z,bool paint);
}
'@
$exe = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../src/AVSystem.Desktop/bin/TimersPhase1/AVSystem.Desktop.exe'))
$info = [Diagnostics.ProcessStartInfo]::new($exe)
$info.UseShellExecute = $false
$info.WorkingDirectory = Split-Path $exe
$info.EnvironmentVariables['TECHNITE_EVENTS_PROVIDER'] = 'Static'
$app = [Diagnostics.Process]::Start($info)
foreach ($i in 1..60) { Start-Sleep -Milliseconds 200; $app.Refresh(); if ($app.MainWindowHandle -ne [IntPtr]::Zero) { break } }
if ($app.MainWindowHandle -eq [IntPtr]::Zero) { throw 'New test process has no window' }
$root = [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
$helpers = Get-Content (Join-Path $PSScriptRoot '../events-static/Native-Test.ps1') -Raw
$begin = $helpers.IndexOf('function Nodes')
$end = $helpers.IndexOf('function Capture')
Invoke-Expression $helpers.Substring($begin, $end-$begin)
$results = [Collections.Generic.List[object]]::new()
function Check($name,[scriptblock]$action) {
 try { &$action; $results.Add(@{test=$name;passed=$true}) }
 catch { $results.Add(@{test=$name;passed=$false;error=$_.Exception.Message}) }
}
function Field($id) { Nodes | Where-Object {$_.Current.AutomationId -eq $id} | Select-Object -First 1 }
function Remaining { (Field 'TimerRemaining').Current.Name }
function State { (Field 'TimerState').Current.Name }
function SetInput($name,$value) { (Find $name 'Edit').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value) }
Click 'Timers & Cues'
Check 'Ready at default duration and truthful delivery' {
 Assert ((Remaining) -eq '10:00') 'Wrong initial duration'
 Assert ((State) -like 'READY*') 'Auto started'
 Assert ((Texts) -match 'Presenter Cue Delivery . Unavailable') 'No unavailable label'
 Assert (!(Find 'Online')) 'False network status'
}
Check 'Start pause resume and reset' {
 Click 'Start timer'; Start-Sleep -Seconds 2; Click 'Pause timer'; $frozen=Remaining
 Assert ((State) -like 'PAUSED*') 'Not paused'; Start-Sleep -Seconds 1
 Assert ((Remaining) -eq $frozen) 'Pause drift'
 Click 'Resume timer'; Start-Sleep -Seconds 2; Click 'Pause timer'
 Assert ((Remaining) -ne $frozen) 'Resume did not run'
 Click 'Reset timer'; Assert ((Remaining) -eq '10:00') 'Reset wrong'
}
Check 'Navigation retains single timer and minimize uses elapsed time' {
 Click 'Start timer'; Click 'Events'; Start-Sleep -Seconds 1; Click 'Timers & Cues'
 Assert ((State) -like 'RUNNING*') 'Navigation lost timer'
 [void][TimerWindow]::ShowWindow($app.MainWindowHandle,6); Start-Sleep -Seconds 3
 [void][TimerWindow]::ShowWindow($app.MainWindowHandle,9); Start-Sleep -Milliseconds 500
 Click 'Pause timer'; Assert ((Remaining) -ne '10:00') 'No countdown while minimized'; Click 'Reset timer'
}
Check 'Custom duration thresholds and expiry' {
 SetInput 'Duration (seconds)' '7'; SetInput 'Warning (seconds)' '5'; SetInput 'Critical (seconds)' '2'; Click 'Apply timer settings'
 Assert ((Remaining) -eq '00:07') 'Configure wrong'
 Click 'Start timer'; Start-Sleep -Milliseconds 2200; Assert ((State) -like '*WARNING*') 'Warning absent'
 Start-Sleep -Milliseconds 2800; Assert ((State) -like '*CRITICAL*') 'Critical absent'
 Start-Sleep -Seconds 3; Assert ((Remaining) -eq '00:00') 'Negative or wrong countdown'
 Assert ((State) -like '*EXPIRED*TIME IS UP*') 'Expiry absent'
}
Check 'Manual cue remains operator only' {
 Click 'Reset timer'; Click 'Preview CRITICAL'
 Assert ((Field 'TimerCue').Current.Name -like '*CRITICAL*manual preview*') 'Manual cue absent'
 Assert ((State) -like 'READY*') 'Manual preview started timer'
 Assert ((Texts) -match 'Presenter Cue Delivery . Unavailable') 'False delivery'
 Click 'Clear manual cue'; Assert ((Field 'TimerCue').Current.Name -notlike '*manual preview*') 'Override stuck'
}
Check 'Invalid thresholds rejected' {
 SetInput 'Critical (seconds)' '6'; Click 'Apply timer settings'
 Assert ((Texts).Contains('thresholds must satisfy')) 'Validation missing'; SetInput 'Critical (seconds)' '2'
}
Check 'Event context change stops and resets without auto start' {
 Click 'Start timer'; Click 'Events'; Click 'Open TEST-EVT-001'; Click 'Timers & Cues'
 Assert ((State) -like 'READY*') 'Event change kept running'
 Assert ((Remaining) -eq '10:00') 'Event retained unrelated duration'
 Assert ((Texts).Contains('Context changed: local timer stopped and reset')) 'Policy absent'
 Click 'Events'; Click 'Event details Agenda'
 $list=Find 'Catalog talks' 'List'
 $items=$list.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem))
 $items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 400
 Click 'Timers & Cues'; Assert ((Remaining) -eq '25:00') 'Talk duration not applied'; Assert ((State) -like 'READY*') 'Talk auto started'
}
Check 'Wide and narrow layouts keep controls inside client width' {
 foreach($width in @(1280,600)) {
  [void][TimerWindow]::MoveWindow($app.MainWindowHandle,30,30,$width,850,$true); Start-Sleep -Milliseconds 600
  $bounds=$root.Current.BoundingRectangle
  foreach($name in @('Start timer','Pause timer','Resume timer','Reset timer','Duration (seconds)','Warning (seconds)','Critical (seconds)')) {
   $node=Find $name; Assert ($null -ne $node) "Missing $name"
   $r=$node.Current.BoundingRectangle; Assert ($r.Left -ge $bounds.Left -and $r.Right -le $bounds.Right) "Horizontal overflow $name at $width"
  }
 }
 [void][TimerWindow]::MoveWindow($app.MainWindowHandle,30,30,1280,900,$true)
}
$output=@{utc=[DateTime]::UtcNow.ToString('o');pid=$app.Id;path=$app.MainModule.FileName;desktopSha256=(Get-FileHash (Join-Path (Split-Path $exe) 'AVSystem.Desktop.dll')).Hash;tests=$results;failed=@($results | Where-Object {!$_.passed}).Count}
$output | ConvertTo-Json -Depth 7 | Tee-Object (Join-Path $PSScriptRoot 'native-results.json')
if ($output.failed) { exit 1 }
