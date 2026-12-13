$ErrorActionPreference='Stop'
$qaRoot=$PSScriptRoot
$h=Get-Content (Join-Path $PSScriptRoot '../timers-phase1/Verify.ps1') -Raw
$h=$h.Substring(0,$h.IndexOf("Click 'Timers & Cues'"))
Invoke-Expression ($h.Replace('bin/TimersPhase1/','bin/TimersAlarmFlash/').Replace('$PSScriptRoot','$qaRoot'))
[void][TimerWindow]::MoveWindow($app.MainWindowHandle,10,10,1376,1039,$true)
Start-Sleep -Milliseconds 600
Click 'Timers & Cues'
Check 'Last-minute flashing begins at threshold; pause reset and resume work' {
 SetInput 'Duration (seconds)' '65';SetInput 'Warning (seconds)' '60';SetInput 'Critical (seconds)' '60'
 Combo 'Sound behavior' 'Warning and end alarm';Click 'Apply timer settings';Click 'Start timer'
 Assert ((State) -notlike '*LAST MINUTE FLASHING*') 'Flashing began above one minute'
 Start-Sleep -Seconds 6;Assert ((State) -like '*LAST MINUTE FLASHING*') 'Last minute not flashing'
 Click 'Pause timer';Assert ((State) -notlike '*LAST MINUTE FLASHING*') 'Paused timer flashes'
 Click 'Resume timer';Assert ((State) -like '*LAST MINUTE FLASHING*') 'Resume did not restore flashing'
 Click 'Reset timer';Assert ((State) -notlike '*LAST MINUTE FLASHING*') 'Reset timer flashes'
}
Check 'Expiry stops flashing and rings alarm until stopped' {
 SetInput 'Duration (seconds)' '2';SetInput 'Warning (seconds)' '2';SetInput 'Critical (seconds)' '1'
 Click 'Apply timer settings';Click 'Start timer';Start-Sleep -Seconds 3
 Assert ((State) -like '*EXPIRED*') 'Not expired'
 Assert ((State) -notlike '*LAST MINUTE FLASHING*') 'Expired timer still flashing'
 Assert ((Find 'Stop alarm' 'Button').Current.IsEnabled) 'No ringing alarm'
 Click 'Stop alarm';Assert (!(Find 'Stop alarm' 'Button').Current.IsEnabled) 'Alarm did not stop'
}
Click 'Reset timer'
SetInput 'Duration (seconds)' '600';SetInput 'Warning (seconds)' '300';SetInput 'Critical (seconds)' '60'
Click 'Apply timer settings'
@{pid=$app.Id;path=$app.MainModule.FileName;tests=$results;failed=@($results | Where-Object {!$_.passed}).Count;final='Ready at 10 minutes, warning and end alarm enabled for this session'} | ConvertTo-Json -Depth 6 | Tee-Object (Join-Path $PSScriptRoot 'native-results.json')
if (@($results | Where-Object {!$_.passed}).Count) {exit 1}
