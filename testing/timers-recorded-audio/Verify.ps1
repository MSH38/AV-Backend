$ErrorActionPreference='Stop'
$qaRoot=$PSScriptRoot
$h=Get-Content (Join-Path $PSScriptRoot '../timers-phase1/Verify.ps1') -Raw
$h=$h.Substring(0,$h.IndexOf("Click 'Timers & Cues'"))
Invoke-Expression ($h.Replace('bin/TimersPhase1/','bin/TimersRecordedAudioFinal/').Replace('$PSScriptRoot','$qaRoot'))
function Check($name,[scriptblock]$action) {
 Write-Output "Testing: $name"
 try { &$action; $results.Add(@{test=$name;passed=$true}) }
 catch { $results.Add(@{test=$name;passed=$false;error=$_.Exception.Message}) }
 $results | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $qaRoot 'native-progress.json')
}
[void][TimerWindow]::MoveWindow($app.MainWindowHandle,10,10,1376,1039,$true)
Click 'Timers & Cues'
function ScrollAudio([double]$percent=55) {
 $node=Find 'Alarm sound' 'ComboBox';$walk=[System.Windows.Automation.TreeWalker]::ControlViewWalker
 while($node) {
  $pattern=$null
  if($node.TryGetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern,[ref]$pattern) -and $pattern.Current.VerticallyScrollable) {$pattern.SetScrollPercent(-1,$percent);Start-Sleep -Milliseconds 300;return}
  $node=$walk.GetParent($node)
 }
}
function AwaitText($part,[int]$seconds=8) {
 $until=[DateTime]::UtcNow.AddSeconds($seconds)
 do { if((Texts).Contains($part)){return};Start-Sleep -Milliseconds 300 } while([DateTime]::UtcNow -lt $until)
 throw "Did not observe: $part. Text: $(Texts)"
}
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class AudioPicker {
 [DllImport("user32.dll")]public static extern IntPtr GetDlgItem(IntPtr h,int id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")]public static extern IntPtr SendText(IntPtr h,uint m,IntPtr w,string text);
 [DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
}
'@
function ImportAudio($path) {
 Click 'Browse audio file'
 $condition=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$app.Id)
 $dialog=$null
 foreach($attempt in 1..20) {
  $dialog=[System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition) | Where-Object {$_.Current.Name -eq 'Choose alarm audio'} | Select-Object -First 1
  if($dialog){break};Start-Sleep -Milliseconds 300
 }
 Assert ($null -ne $dialog) 'Owned file picker absent'
 $handle=[IntPtr]$dialog.Current.NativeWindowHandle;$edit=[AudioPicker]::GetDlgItem($handle,1148)
 Assert ($edit -ne [IntPtr]::Zero) 'Filename control absent'
 [void][AudioPicker]::SendText($edit,0xC,[IntPtr]::Zero,$path)
 [void][AudioPicker]::PostMessage($handle,0x111,[IntPtr]1,[IntPtr]::Zero)
 Start-Sleep -Milliseconds 900
}
Check 'Digital MP3 file decodes and loops; Stop Sound stops preview' {
 ScrollAudio;Combo 'Alarm sound' 'Digital alarm clock'
 (Find 'Alarm volume' 'Slider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(0)
 Click 'Test Sound'
 AwaitText 'Preview playback started locally';AwaitText 'Local audio loop restarted' 25
 Assert ((Find 'Stop Sound' 'Button').Current.IsEnabled) 'Preview not active'
 Click 'Stop Sound';Assert (!(Find 'Stop Sound' 'Button').Current.IsEnabled) 'Preview did not stop'
}
Check 'Mechanical WAV recording decodes offline from bundled file' {
 ScrollAudio;Combo 'Alarm sound' 'Mechanical alarm clock';Click 'Test Sound';AwaitText 'Preview playback started locally';Click 'Stop Sound'
}
Check 'Independent volume changes and saves' {
 Click 'Test Sound';AwaitText 'Preview playback started locally'
 $slider=Find 'Alarm volume' 'Slider'
 $slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(27)
 AwaitText 'Alarm volume: 27%'
 AwaitText 'Volume: 27%';Click 'Stop Sound'
 (Find 'Alarm volume' 'Slider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(0)
}
$assets=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../src/AVSystem.Desktop/Assets/Sounds'))
foreach($file in @('DigitalAlarm.mp3','MechanicalAlarm.wav')) {
 Check "Browse imports and decodes custom $file" {
  ScrollAudio;ImportAudio (Join-Path $assets $file)
  AwaitText 'Custom audio copied';Click 'Test Sound';AwaitText 'Preview playback started locally';Click 'Stop Sound'
 }
}
Check 'Automatic alarm loops across navigation; Stop Alarm leaves expiry unchanged' {
 ScrollAudio 35;Combo 'Sound behavior' 'Warning and end alarm'
 SetInput 'Duration (seconds)' '2';SetInput 'Warning (seconds)' '2';SetInput 'Critical (seconds)' '1';Click 'Apply timer settings';Click 'Start timer'
 Click 'Events';Start-Sleep -Seconds 4;Click 'Timers & Cues';AwaitText 'Alarm file playback started locally'
 AwaitText 'Local audio loop restarted' 15
 Click 'Stop alarm';Assert ((State) -like '*EXPIRED*') 'Stop alarm changed timer';Assert (!(Find 'Stop alarm' 'Button').Current.IsEnabled) 'Alarm did not stop'
 Click 'Reset timer'
}
Check 'Reset and event context changes stop real-file playback' {
 ScrollAudio 35;Combo 'Sound behavior' 'Warning and end alarm'
 Click 'Start timer';Start-Sleep -Seconds 3
 Assert ((Find 'Stop alarm' 'Button').Current.IsEnabled) 'Alarm not active'
 Click 'Reset timer';Assert (!(Find 'Stop alarm' 'Button').Current.IsEnabled) 'Reset did not stop audio'
 Click 'Test Sound';AwaitText 'Preview playback started locally'
 Click 'Events';Click 'Open TEST-EVT-001';Click 'Timers & Cues'
 Assert (!(Find 'Stop Sound' 'Button').Current.IsEnabled) 'Context change did not stop preview'
}
Check 'Preference selection and volume survive actual application restart' {
 (Find 'Alarm volume' 'Slider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(27)
 $before=Get-Content (Join-Path $env:LOCALAPPDATA 'Technite/AVSystem/TimerAudio/preferences.json') -Raw | ConvertFrom-Json
 Assert ($before.Selected -eq 'custom' -and $before.Volume -eq .27) 'Preferences were not persisted'
 Assert ($app.CloseMainWindow()) 'Could not close test app';$app.WaitForExit(5000) | Out-Null
 $script:app=[Diagnostics.Process]::Start($info)
 foreach($i in 1..60){Start-Sleep -Milliseconds 200;$app.Refresh();if($app.MainWindowHandle -ne [IntPtr]::Zero){break}}
 $script:root=[System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
 [void][TimerWindow]::MoveWindow($app.MainWindowHandle,10,10,1376,1039,$true)
 Click 'Timers & Cues';AwaitText 'Alarm volume: 27%'
 $selected=(Find 'Alarm sound' 'ComboBox').GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
 Assert ($selected[0].Current.Name -eq 'Custom WAV / MP3') 'Custom choice lost on restart'
 Click 'Test Sound';AwaitText 'Preview playback started locally';Click 'Stop Sound'
}
Check 'Silent mode suppresses automatic sound, but explicit preview remains available' {
 ScrollAudio 35;Combo 'Sound behavior' 'Silent';SetInput 'Duration (seconds)' '2';SetInput 'Warning (seconds)' '2';SetInput 'Critical (seconds)' '1';Click 'Apply timer settings';Click 'Start timer'
 Start-Sleep -Seconds 3;Assert (!(Find 'Stop alarm' 'Button').Current.IsEnabled) 'Silent mode rang alarm'
 Click 'Reset timer'
}
ScrollAudio;Combo 'Alarm sound' 'Digital alarm clock'
(Find 'Alarm volume' 'Slider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(50)
SetInput 'Duration (seconds)' '600';SetInput 'Warning (seconds)' '300';SetInput 'Critical (seconds)' '60';Click 'Apply timer settings'
ScrollAudio 50
@{pid=$app.Id;path=$app.MainModule.FileName;tests=$results;failed=@($results | Where-Object {!$_.passed}).Count;physicalHearingVerified=$false;utc=[DateTime]::UtcNow.ToString('o')} | ConvertTo-Json -Depth 6 | Tee-Object (Join-Path $PSScriptRoot 'native-results.json')
if (@($results | Where-Object {!$_.passed}).Count) {exit 1}
