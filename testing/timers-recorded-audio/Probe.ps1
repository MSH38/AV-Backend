$ErrorActionPreference='Stop'
$qaRoot=$PSScriptRoot
$prefix=Get-Content (Join-Path $PSScriptRoot '../timers-phase1/Verify.ps1') -Raw
$prefix=$prefix.Substring(0,$prefix.IndexOf("Click 'Timers & Cues'"))
Invoke-Expression ($prefix.Replace('bin/TimersPhase1/','bin/TimersRecordedAudioDiagnostics/').Replace('$PSScriptRoot','$qaRoot'))
[void][TimerWindow]::MoveWindow($app.MainWindowHandle,10,10,1376,1039,$true)
Click 'Timers & Cues'
$source=Get-Content (Join-Path $qaRoot 'Verify.ps1') -Raw
$offset=$source.IndexOf('function ScrollAudio')
Invoke-Expression $source.Substring($offset,$source.IndexOf("Add-Type @'",$offset)-$offset)
ScrollAudio;Combo 'Alarm sound' 'Digital alarm clock';Click 'Test Sound'
foreach($i in 1..4){Start-Sleep -Seconds 4; (Nodes | Where-Object {$_.Current.Name -like '*Position:*' -or $_.Current.Name -like '*playback*' -or $_.Current.Name -like '*loop restarted*' -or $_.Current.Name -like '*Loading selected*'} | ForEach-Object {$_.Current.Name})}
"Probe PID=$($app.Id)"
Click 'Stop Sound'
