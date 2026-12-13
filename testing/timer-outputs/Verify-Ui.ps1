$ErrorActionPreference='Stop'
$qaRoot=$PSScriptRoot
$h=Get-Content (Join-Path $PSScriptRoot '../timers-phase1/Verify.ps1') -Raw
$h=$h.Substring(0,$h.IndexOf("Click 'Timers & Cues'"))
Invoke-Expression ($h.Replace('bin/TimersPhase1/','bin/TimerOutputsVerified/').Replace('$PSScriptRoot','$qaRoot'))
$sourceApp=$app;$sourceRoot=$root
[void][TimerWindow]::MoveWindow($sourceApp.MainWindowHandle,10,10,1376,1039,$true)
function Check($name,[scriptblock]$body) {
 Write-Output "Testing: $name"
 try { &$body;$results.Add(@{test=$name;passed=$true}) }
 catch { $results.Add(@{test=$name;passed=$false;error=$_.Exception.Message}) }
 $results | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $qaRoot 'native-ui-progress.json')
}
function WindowFor($process,$name) {
 $condition=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id)
 foreach($i in 1..30) {
  $scope=if($name -like 'Select trusted*'){[System.Windows.Automation.TreeScope]::Descendants}else{[System.Windows.Automation.TreeScope]::Children}
  $found=[System.Windows.Automation.AutomationElement]::RootElement.FindAll($scope,$condition) | Where-Object {$_.Current.Name -like $name} | Select-Object -First 1
  if($found){return $found};Start-Sleep -Milliseconds 200
 }
 throw "No owned window matching $name for PID $($process.Id)"
}
function Target($process,$window) {$script:app=$process;$script:root=$window}
function SetEdit($name,$value) {(Find $name 'Edit').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)}
function AwaitText($text) {
 foreach($i in 1..30){if((Texts).Contains($text)){return};Start-Sleep -Milliseconds 250}
 throw "Did not observe $text; current text: $(Texts)"
}
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class TimerCertificatePicker {
 [DllImport("user32.dll")]public static extern IntPtr GetDlgItem(IntPtr h,int id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")]public static extern IntPtr SendText(IntPtr h,uint m,IntPtr w,string text);
 [DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
}
'@
function Pair($path) {
 Click 'Pair trusted peer public certificate'
 $dialog=WindowFor $app 'Select trusted timer peer certificate'
 $handle=[IntPtr]$dialog.Current.NativeWindowHandle
 $edit=[TimerCertificatePicker]::GetDlgItem($handle,1148);Assert ($edit -ne [IntPtr]::Zero) 'No certificate filename control'
 [void][TimerCertificatePicker]::SendText($edit,0xC,[IntPtr]::Zero,$path)
 [void][TimerCertificatePicker]::PostMessage($handle,0x111,[IntPtr]1,[IntPtr]::Zero)
 Start-Sleep -Milliseconds 700
 AwaitText 'Selected peer SHA-256:'
}
function ExportPublic($role,$path) {
 $store=[Security.Cryptography.X509Certificates.X509Store]::new('My','CurrentUser');$store.Open('ReadOnly')
 try {
  $certificate=$store.Certificates | Where-Object {$_.FriendlyName -eq "TechniteTimer-$role" -and $_.HasPrivateKey -and $_.NotAfter -gt [DateTime]::Now} | Select-Object -First 1
  Assert ($null -ne $certificate) 'No local device identity created'
  [IO.File]::WriteAllBytes($path,$certificate.Export([Security.Cryptography.X509Certificates.X509ContentType]::Cert))
 } finally {$store.Close()}
}
Click 'Timers & Cues';Click 'Configure timer outputs'
$sourceSetup=WindowFor $sourceApp 'Technite Timer Output Routing'
Target $sourceApp $sourceSetup
$sourceCer=Join-Path $qaRoot 'qa-media-server-public.cer';ExportPublic 'MediaServer' $sourceCer
$receiverInfo=[Diagnostics.ProcessStartInfo]::new($exe);$receiverInfo.UseShellExecute=$false;$receiverInfo.Arguments='--timer-receiver'
$receiverApp=[Diagnostics.Process]::Start($receiverInfo)
$receiverRoot=WindowFor $receiverApp 'Technite Podium Timer Receiver*'
Target $receiverApp $receiverRoot
$receiverCer=Join-Path $qaRoot 'qa-podium-public.cer';ExportPublic 'Podium' $receiverCer
$reservation=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0);$reservation.Start();$listenPort=$reservation.LocalEndpoint.Port;$reservation.Stop()
Check 'Receiver has real display inventory and no local timer/audio controls' {
 Assert ($null -ne (Find 'Detected physical displays' 'List')) 'Inventory absent'
 Assert (!(Find 'Start timer' 'Button') -and !(Find 'Test Sound' 'Button')) 'Receiver exposed authority or audio'
 Assert ((Texts).Contains('No authoritative state received.')) 'Receiver invented a timer state'
}
Check 'Manual pinned-certificate pairing establishes authenticated UI exchange' {
 Pair $sourceCer;SetEdit 'Timer channel' 'qa-timer-channel';SetEdit 'Receiver bind address' '127.0.0.1';SetEdit 'Receiver TLS port' "$listenPort"
 Click 'Start authenticated timer receiver';AwaitText 'Listening with mutual TLS:'
 Start-Sleep -Milliseconds 400
 Assert (!(Find 'Timer channel' 'Edit').Current.IsEnabled) 'Receiver channel remained editable during active listener'
 Target $sourceApp $sourceSetup;Pair $receiverCer;SetEdit 'Timer channel' 'qa-timer-channel';SetEdit 'Podium endpoint' "wss://127.0.0.1:$listenPort/timer"
 Click 'Connect paired Podium';AwaitText 'Receiver acknowledged version';AwaitText '0 assigned renderers'
 Target $receiverApp $receiverRoot;AwaitText 'Receiver estimate:';AwaitText 'synchronized state'
}
Check 'Media Server controls pause/resume/reset; receiver only renders acknowledged state' {
 Target $sourceApp $sourceRoot
 SetInput 'Duration (seconds)' '60';SetInput 'Warning (seconds)' '30';SetInput 'Critical (seconds)' '10';Click 'Apply timer settings';Click 'Start timer'
 Target $receiverApp $receiverRoot;AwaitText 'Running'
 Target $sourceApp $sourceRoot;Click 'Pause timer'
 Target $receiverApp $receiverRoot;AwaitText 'Paused'
 Target $sourceApp $sourceRoot;Click 'Resume timer'
 Target $receiverApp $receiverRoot;AwaitText 'Running'
}
Check 'Disconnect keeps authority running and marks receiver estimate stale; reconnect does not restart' {
 Target $sourceApp $sourceSetup;Click 'Disconnect Podium'
 Target $receiverApp $receiverRoot;AwaitText 'STALE / disconnected'
 Target $sourceApp $sourceRoot;Assert ((State) -like 'RUNNING*') 'Source timer stopped on network loss'
 Target $sourceApp $sourceSetup;Start-Sleep -Milliseconds 800;Click 'Connect paired Podium';AwaitText 'Receiver acknowledged version'
 Target $receiverApp $receiverRoot;AwaitText 'synchronized state';AwaitText 'Running'
 Target $sourceApp $sourceRoot;Assert ((Remaining) -ne '01:00') 'Timer restarted on reconnect';Click 'Reset timer'
 Target $receiverApp $receiverRoot;AwaitText 'Ready';AwaitText '01:00'
}
Check 'Physical output remains opt-in and receiver display inventory is returned to controller' {
 Target $sourceApp $sourceSetup;AwaitText '0 assigned renderers'
 Assert (!(Find 'Open selected timer outputs' 'Button').Current.IsOffscreen -or (Find 'Open selected timer outputs' 'Button').Current.IsEnabled) 'No explicit output control'
 Assert ((Texts).Contains('DISPLAY')) 'Receiver/local physical identity not shown'
}
Target $sourceApp $sourceRoot
SetInput 'Duration (seconds)' '600';SetInput 'Warning (seconds)' '300';SetInput 'Critical (seconds)' '60';Click 'Apply timer settings'
@{sourcePid=$sourceApp.Id;receiverPid=$receiverApp.Id;receiverEndpoint="wss://127.0.0.1:$listenPort/timer";physicalDeliveryVerified=$false;tests=$results;failed=@($results | Where-Object {!$_.passed}).Count;utc=[DateTime]::UtcNow.ToString('o')} | ConvertTo-Json -Depth 6 | Tee-Object (Join-Path $qaRoot 'native-ui-results.json')
if(@($results | Where-Object {!$_.passed}).Count){exit 1}
