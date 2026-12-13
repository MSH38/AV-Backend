$ErrorActionPreference='Stop'
$qaRoot=$PSScriptRoot
$h=Get-Content (Join-Path $PSScriptRoot '../timers-phase1/Verify.ps1') -Raw
$h=$h.Substring(0,$h.IndexOf("Click 'Timers & Cues'"))
Invoke-Expression ($h.Replace('bin/TimersPhase1/','bin/TimersMinutes/').Replace('$PSScriptRoot','$qaRoot'))
[void][TimerWindow]::MoveWindow($app.MainWindowHandle,10,10,1376,1039,$true)
Click 'Timers & Cues'
function Value($name) { (Find $name 'Edit').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
Check 'Minutes convert existing fields and apply fractions correctly' {
 Combo 'Time units' 'Minutes'
 Assert ((Value 'Duration (minutes)') -eq '10') '600 seconds did not become 10 minutes'
 SetInput 'Duration (minutes)' '1.5';SetInput 'Warning (minutes)' '0.5';SetInput 'Critical (minutes)' '0.25';Click 'Apply timer settings'
 Assert ((Remaining) -eq '01:30') 'Fractional minutes not applied'
}
Check 'Seconds preserve actual time and unsaved edits convert back' {
 Combo 'Time units' 'Seconds';Assert ((Value 'Duration (seconds)') -eq '90') 'Seconds conversion wrong'
 Assert ((Value 'Warning (seconds)') -eq '30') 'Warning conversion wrong'
 Assert ((Value 'Critical (seconds)') -eq '15') 'Critical conversion wrong'
 SetInput 'Duration (seconds)' '120';Combo 'Time units' 'Minutes'
 Assert ((Value 'Duration (minutes)') -eq '2') 'Unsaved edit lost'
 Assert ((Remaining) -eq '01:30') 'Unit conversion changed live duration without Apply'
 Click 'Apply timer settings';Assert ((Remaining) -eq '02:00') '2 minute duration wrong'
}
Check 'Invalid input blocks unit change without data loss' {
 SetInput 'Duration (minutes)' 'bad';Combo 'Time units' 'Seconds'
 Assert ((Value 'Duration (minutes)') -eq 'bad') 'Invalid input discarded'
 Assert ((Texts).Contains('Fix the values before switching units.')) 'No conversion error explained'
 SetInput 'Duration (minutes)' '10';SetInput 'Warning (minutes)' '5';SetInput 'Critical (minutes)' '1';Click 'Apply timer settings'
}
Check 'Unit choice survives navigation and cannot edit a running timer' {
 Click 'Start timer';Assert (!(Find 'Time units' 'ComboBox').Current.IsEnabled) 'Unit editor enabled while running'
 Click 'Pause timer';Assert (!(Find 'Time units' 'ComboBox').Current.IsEnabled) 'Unit editor enabled while paused'
 Click 'Reset timer';Click 'Events';Click 'Timers & Cues'
 Assert ((Value 'Duration (minutes)') -eq '10') 'Minutes choice lost on navigation'
 Assert ((Remaining) -eq '10:00') 'Timer duration changed on navigation'
}
@{pid=$app.Id;path=$app.MainModule.FileName;tests=$results;failed=@($results | Where-Object {!$_.passed}).Count;final='Ready at 10 minutes, minute inputs selected'} | ConvertTo-Json -Depth 6 | Tee-Object (Join-Path $PSScriptRoot 'native-results.json')
if (@($results | Where-Object {!$_.passed}).Count) {exit 1}
