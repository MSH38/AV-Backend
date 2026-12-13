$ErrorActionPreference='Stop'
$qaRoot=$PSScriptRoot
$h=Get-Content (Join-Path $PSScriptRoot '../timers-phase1/Verify.ps1') -Raw
$h=$h.Substring(0,$h.IndexOf("Click 'Timers & Cues'"))
Invoke-Expression ($h.Replace('bin/TimersPhase1/','bin/TimersAlarm/').Replace('$PSScriptRoot','$qaRoot'))
Click 'Timers & Cues'
Check 'Test alarm loops until stopped without starting timer' {
 Combo 'Sound behavior' 'Warning and end alarm'; Click 'Test sound'
 Assert ((Find 'Stop alarm' 'Button').Current.IsEnabled) 'Alarm not active'
 Start-Sleep -Seconds 4
 Assert ((Find 'Stop alarm' 'Button').Current.IsEnabled) 'Alarm stopped by itself'
 Assert ((State) -like 'READY*') 'Test started timer'
 Click 'Stop alarm'; Assert (!(Find 'Stop alarm' 'Button').Current.IsEnabled) 'Stop did not work'
}
Check 'Expiry alarm persists after navigation and can be acknowledged once' {
 SetInput 'Duration (seconds)' '3';SetInput 'Warning (seconds)' '2';SetInput 'Critical (seconds)' '1'
 Click 'Apply timer settings';Click 'Start timer';Click 'Events';Start-Sleep -Seconds 4;Click 'Timers & Cues'
 Assert ((Find 'Stop alarm' 'Button').Current.IsEnabled) 'Expiry alarm absent'
 Click 'Stop alarm';Start-Sleep -Seconds 2
 Assert (!(Find 'Stop alarm' 'Button').Current.IsEnabled) 'Alarm retriggered after acknowledgment'
 Assert ((State) -like '*EXPIRED*') 'Acknowledgment reset timer unexpectedly'
}
Check 'Reset cancels alarm' {
 Click 'Reset timer';Click 'Start timer';Start-Sleep -Seconds 4
 Assert ((Find 'Stop alarm' 'Button').Current.IsEnabled) 'No expiry ring'
 Click 'Reset timer';Assert (!(Find 'Stop alarm' 'Button').Current.IsEnabled) 'Reset left alarm running'
}
Check 'Event change cancels test alarm' {
 Click 'Test sound';Assert ((Find 'Stop alarm' 'Button').Current.IsEnabled) 'Test ring missing'
 Click 'Events';Click 'Open TEST-EVT-001';Click 'Timers & Cues'
 Assert (!(Find 'Stop alarm' 'Button').Current.IsEnabled) 'Context change left old alarm running'
}
@{pid=$app.Id;path=$app.MainModule.FileName;tests=$results;failed=@($results | Where-Object {!$_.passed}).Count} | ConvertTo-Json -Depth 6 | Tee-Object (Join-Path $PSScriptRoot 'native-results.json')
if (@($results | Where-Object {!$_.passed}).Count) {exit 1}
