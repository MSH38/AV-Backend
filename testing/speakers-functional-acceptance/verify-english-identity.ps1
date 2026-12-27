param([int]$ProcessId,[switch]$ReviewActions,[switch]$Profile)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class EnglishMouse {
 [StructLayout(LayoutKind.Sequential)]public struct P{public int X,Y;public P(int x,int y){X=x;Y=y;}}
 [DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("kernel32.dll")]public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")]public static extern bool AttachThreadInput(uint a,uint b,bool on);
 [DllImport("user32.dll")]public static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")]public static extern IntPtr WindowFromPoint(P p);
 [DllImport("user32.dll")]public static extern IntPtr GetAncestor(IntPtr h,uint f);
 [DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")]public static extern void mouse_event(uint f,uint x,uint y,uint d,UIntPtr e);
 public static bool Focus(IntPtr h){uint p;uint active=GetWindowThreadProcessId(GetForegroundWindow(),out p),own=GetCurrentThreadId();bool attached=active!=0&&active!=own&&AttachThreadInput(own,active,true);try{BringWindowToTop(h);SetForegroundWindow(h);}finally{if(attached)AttachThreadInput(own,active,false);}return GetForegroundWindow()==h;}
}
'@
$process=Get-Process -Id $ProcessId
if($process.Path -notlike '*EnglishIdentity-Demo-Release\AVSystem.Desktop.exe'){throw 'Wrong executable'}
$pc=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$ProcessId)
$window=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,$pc)|Where-Object {$_.Current.Name -like 'Technite*Event Operations'}|Select-Object -First 1
if(!$window -or $window.Current.ItemStatus -notlike 'Mode=Gated Static Demo;*'){throw 'Wrong shell or gates'}
$handle=[IntPtr]$window.Current.NativeWindowHandle
function Root{[Windows.Automation.AutomationElement]::FromHandle($handle)}
function Find($value,[switch]$Id){
 $prop=if($Id){[Windows.Automation.AutomationElement]::AutomationIdProperty}else{[Windows.Automation.AutomationElement]::NameProperty}
 (Root).FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new($prop,$value))|Where-Object {!$_.Current.IsOffscreen -and $_.Current.IsEnabled}|Select-Object -Last 1
}
function Wait($value,[switch]$Id){for($i=0;$i -lt 60;$i++){$x=Find $value -Id:$Id;if($x){return $x};Start-Sleep -Milliseconds 100};throw "Missing visible control: $value"}
function Click($value,[switch]$Id){
 $x=Wait $value -Id:$Id
 if(![EnglishMouse]::Focus($handle)){throw 'Foreground blocked; no click sent'}
 $r=$x.Current.BoundingRectangle;$point=[EnglishMouse+P]::new([int]($r.Left+$r.Width/2),[int]($r.Top+$r.Height/2))
 if([EnglishMouse]::GetAncestor([EnglishMouse]::WindowFromPoint($point),2) -ne $handle){throw "Obstructed target: $value"}
 [void][EnglishMouse]::SetCursorPos($point.X,$point.Y);[EnglishMouse]::mouse_event(2,0,0,0,[UIntPtr]::Zero);[EnglishMouse]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
 Start-Sleep -Milliseconds 900
}
$user=Wait 'User profile'
if($user.Current.ItemStatus -ne 'Name=Mahmoud Heikal; Initials=MH; Role=Media Server Operator'){throw 'Header profile identity mismatch'}
if($Profile){Click 'User profile';$null=Wait 'Mahmoud Heikal';Write-Output 'PASS: native header profile opens with centralized Mahmoud Heikal / MH / existing role.';return}
if($ReviewActions){
 Click Presentations
 Click 'History:EVT-2026-042-TALK-02:EVT-2026-042-TALK-02-PRES-01' -Id
 $pres='EVT-2026-042-TALK-02-PRES-01'
 function Details($n){Click ('DetailsVersion:'+('{0}-V{1:000}' -f $pres,$n)) -Id;$null=Wait VersionDetailsCloseTop -Id}
 function Note($text){(Wait VersionReviewNote -Id).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($text);Start-Sleep -Milliseconds 200}
 Details 3;Note 'English Demo identity approval check.';Click VersionReviewApprove -Id
 $null=Wait 'Approved by: Mahmoud Heikal (Demo operator)'
 Click VersionDetailsCloseTop -Id
 Details 1;Note 'English Demo identity rejection check.';Click VersionReviewReject -Id
 $null=Wait 'Rejected by: Mahmoud Heikal (Demo operator)'
 Click VersionDetailsCloseTop -Id
 Details 1;Note 'English Demo identity reapproval check.';Click VersionReviewApprove -Id
 $null=Wait 'Approved by: Mahmoud Heikal (Demo operator)';Click VersionDetailsCloseTop -Id
 $before=Get-Content -Raw (Join-Path $PSScriptRoot 'actual-run-history-01/english-identity-before.json')|ConvertFrom-Json
 $manifest=Get-Content -Raw (Join-Path $PSScriptRoot 'actual-run-history-01/historical-fixture.json')|ConvertFrom-Json
 $originalVersion=@($manifest.Versions|Where-Object {$_.Id -in $before.Defaults.PSObject.Properties.Value})
 if($originalVersion.Count -ne 1){throw 'Cannot resolve original fixture default'}
 foreach($n in @(1,$originalVersion[0].VersionNumber)){
  Click ('DefaultVersion:'+('{0}-V{1:000}' -f $pres,$n)) -Id;Click Confirm
  $null=Wait 'Set by: Mahmoud Heikal'
 }
 Click HistoryCloseTop -Id
}
Click Speakers
$null=Wait 'Mahmoud Heikal'
$texts=(Root).FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text))|ForEach-Object {$_.Current.Name}
if(($texts -join ' ') -match '[\u0600-\u06ff]'){throw 'Arabic remains visible in the fictional speaker directory'}
if(!($texts | Where-Object {$_ -like 'Associate Professor*Fictional Medical Horizons Institute'})){throw 'English professional metadata missing'}
Write-Output 'PASS: complete gated desktop; header and sidebar Mahmoud Heikal / MH; English Speakers metadata; stable native review/default actions when requested.'
