param([Parameter(Mandatory)][int]$ProcessId,[Parameter(Mandatory)][string]$FixtureRoot,[switch]$VisualOnly,[switch]$ReviewDetails,[switch]$RestartReviews,[switch]$DefaultIdentity,[switch]$RestartDefault)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;using System.Drawing;using System.Runtime.InteropServices;
public static class CleanupMouse{
 [StructLayout(LayoutKind.Sequential)]public struct R{public int L,T,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)]public struct P{public int X,Y;public P(int x,int y){X=x;Y=y;}}
 [DllImport("user32.dll")]public static extern bool GetClientRect(IntPtr h,out R r);
 [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out R r);
 [DllImport("user32.dll")]public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int height,bool draw);
 [DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]public static extern IntPtr WindowFromPoint(P p);
 [DllImport("user32.dll")]public static extern IntPtr GetAncestor(IntPtr h,uint flags);
 [DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")]public static extern void mouse_event(uint f,uint x,uint y,uint d,UIntPtr e);
 [DllImport("user32.dll")]public static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
 [DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 [DllImport("user32.dll")]public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
 [DllImport("user32.dll")]public static extern uint GetDpiForWindow(IntPtr h);
 public static void Resize(IntPtr h,int width,int height){SetThreadDpiAwarenessContext(new IntPtr(-4));for(int i=0;i<5;i++){R c,w;GetClientRect(h,out c);GetWindowRect(h,out w);MoveWindow(h,0,0,width+w.Right-w.L-c.Right,height+w.Bottom-w.T-c.Bottom,true);System.Threading.Thread.Sleep(250);GetClientRect(h,out c);if(c.Right==width&&c.Bottom==height)return;}throw new Exception("Requested viewport unavailable");}
 public static void Save(IntPtr h,string path){System.Threading.Thread.Sleep(600);R r;GetClientRect(h,out r);using(var b=new Bitmap(r.Right,r.Bottom))using(var g=Graphics.FromImage(b)){var dc=g.GetHdc();try{if(!PrintWindow(h,dc,3))throw new Exception("Native capture failed");}finally{g.ReleaseHdc(dc);}b.Save(path,System.Drawing.Imaging.ImageFormat.Png);}}
}
'@
$p=Get-Process -Id $ProcessId
$required=if($DefaultIdentity){'*DefaultIdentity-Demo-Release\AVSystem.Desktop.exe'}elseif($ReviewDetails){'*ReviewDetails-Demo-Release\AVSystem.Desktop.exe'}else{'*HistoryCleanup-Demo-Release\AVSystem.Desktop.exe'}
if($p.Path -notlike $required){throw 'Exact corrected executable required'}
$wc=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$ProcessId)
for($i=0;$i -lt 150;$i++){$window=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,$wc)|Where-Object {$_.Current.Name -like 'Technite*Event Operations'}|Select-Object -First 1;if($window){break};Start-Sleep -Milliseconds 100}
if(!$window){throw 'Complete Technite shell did not become available'}
$handle=[IntPtr]$window.Current.NativeWindowHandle
function Root{[Windows.Automation.AutomationElement]::FromHandle($handle)}
function Find($value,[switch]$Id,[switch]$Button){
 $prop=if($Id){[Windows.Automation.AutomationElement]::AutomationIdProperty}else{[Windows.Automation.AutomationElement]::NameProperty}
 $c=[Windows.Automation.PropertyCondition]::new($prop,$value)
 (Root).FindAll([Windows.Automation.TreeScope]::Descendants,$c)|Where-Object {$_.Current.IsEnabled -and !$_.Current.IsOffscreen -and (!$Button -or $_.Current.ControlType -eq [Windows.Automation.ControlType]::Button)}|Select-Object -Last 1
}
function Wait($value,[switch]$Id,[switch]$Button){for($i=0;$i -lt 100;$i++){$x=Find $value -Id:$Id -Button:$Button;if($x){return $x};Start-Sleep -Milliseconds 100};throw "Missing visible control: $value"}
function Focus-Native{
 [void][CleanupMouse]::SetForegroundWindow($handle);Start-Sleep -Milliseconds 150
 if([CleanupMouse]::GetForegroundWindow() -ne $handle){throw 'Foreground blocked; no native input sent'}
}
function Click($value,[switch]$Id){
 $x=Wait $value -Id:$Id -Button
 if($VisualOnly){$x.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 700;return}
 Focus-Native
 $r=$x.Current.BoundingRectangle;$pt=[CleanupMouse+P]::new([int]($r.Left+$r.Width/2),[int]($r.Top+$r.Height/2))
 if([CleanupMouse]::GetAncestor([CleanupMouse]::WindowFromPoint($pt),2) -ne $handle){throw "Click target obstructed: $value"}
 [void][CleanupMouse]::SetCursorPos($pt.X,$pt.Y);[CleanupMouse]::mouse_event(2,0,0,0,[UIntPtr]::Zero);[CleanupMouse]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
 Start-Sleep -Milliseconds 700
}
function Key($key){Focus-Native;[CleanupMouse]::keybd_event($key,0,0,[UIntPtr]::Zero);[CleanupMouse]::keybd_event($key,0,2,[UIntPtr]::Zero);Start-Sleep -Milliseconds 350}
$pres='EVT-2026-042-TALK-02-PRES-01'
function Open-History{Click ('History:EVT-2026-042-TALK-02:'+$pres) -Id;$null=Wait HistoryCloseTop -Id}
if($DefaultIdentity){
 $expected=Get-Content -Raw (Join-Path $FixtureRoot 'default-selection-before.json')|ConvertFrom-Json
 [CleanupMouse]::Resize($handle,1440,900)
 if(Find PromoteVersionCloseTop -Id){Click PromoteVersionCloseTop -Id}
 if(Find VersionDetailsCloseTop -Id){Click VersionDetailsCloseTop -Id}
 if(!(Find HistoryCloseTop -Id)){Click Presentations;Open-History}
 function Check-Selection($number){
  $null=Wait ('Default presentation: v'+$number+' '+[char]0xB7+' Explicit selection')
  $null=Wait ('Set by: '+$expected.UserName)
  $date=Wait DefaultSelectedAt -Id
  if([string]::IsNullOrWhiteSpace($date.Current.Name)){throw 'Selection timestamp missing'}
 }
 function Promotion($number){Click ('DefaultVersion:'+('{0}-V{1:000}' -f $pres,$number)) -Id;$null=Wait PromoteVersionCloseTop -Id}
 function Check-Details{
  Click ('DetailsVersion:'+('{0}-V{1:000}' -f $pres,$expected.OriginalVersion)) -Id
  $null=Wait VersionDetailsCloseTop -Id
  $null=Wait ('Set by: '+$expected.UserName)
  $c=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text)
  if(!((Root).FindAll([Windows.Automation.TreeScope]::Descendants,$c)|Where-Object {$_.Current.IsEnabled -and $_.Current.Name -like 'Selected at: *'})){throw 'Details selection timestamp missing'}
  [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'default-selection-details.png'))
  Click VersionDetailsCloseTop -Id
 }
 if($RestartDefault){
  Check-Selection $expected.OriginalVersion;Check-Details
  [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'default-selection-after-restart.png'))
  Write-Output 'PASS: actual selector and timestamp persist after restart in History and Details. History left open.'
  return
 }
 Promotion $expected.FirstVersion
 $cancel=(Wait Cancel -Button).Current.BoundingRectangle;$confirm=(Wait Confirm -Button).Current.BoundingRectangle
 $c=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text)
 $event=(Root).FindAll([Windows.Automation.TreeScope]::Descendants,$c)|Where-Object {$_.Current.IsEnabled -and $_.Current.Name -like 'Event: *'}|Select-Object -Last 1
 $scale=96.0/[CleanupMouse]::GetDpiForWindow($handle)
 $gap=($confirm.Left-$cancel.Right)*$scale;$above=($cancel.Top-$event.Current.BoundingRectangle.Bottom)*$scale
 if([Math]::Abs($gap-12) -gt 0.1 -or [Math]::Abs($above-16) -gt 0.1 -or $cancel.Height*$scale -ne 32 -or $confirm.Height*$scale -ne 32){throw 'Confirmation spacing/heights regressed'}
 [pscustomobject]@{GapDIP=$gap;AboveDIP=$above;HeightDIP=$cancel.Height*$scale}|ConvertTo-Json|Set-Content (Join-Path $FixtureRoot 'default-selection-spacing.json')
 [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'default-selection-danger-close.png'))
 if($VisualOnly){Write-Output 'Visual-only confirmation inspection; no selections modified.';return}
 Click PromoteVersionCloseTop -Id
 $null=Wait ('Default presentation: v'+$expected.OriginalVersion+' '+[char]0xB7+' Explicit selection')
 Promotion $expected.FirstVersion;Click Cancel
 $null=Wait ('Default presentation: v'+$expected.OriginalVersion+' '+[char]0xB7+' Explicit selection')
 Promotion $expected.FirstVersion;Key 27
 if(Find PromoteVersionCloseTop -Id){throw 'Escape did not dismiss promotion'}
 Promotion $expected.FirstVersion;Click Confirm;Check-Selection $expected.FirstVersion
 [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'default-selection-first.png'))
 Promotion $expected.OriginalVersion;Click Confirm;Check-Selection $expected.OriginalVersion
 Check-Details
 [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'default-selection-identity.png'))
 Write-Output 'PASS: red X, Cancel and Escape leave default unchanged; two actual Confirm promotions refresh selector/timestamp; Details attribution and 12/16/32 DIP geometry verified.'
 return
}
if($ReviewDetails){
 $expected=Get-Content -Raw (Join-Path $FixtureRoot 'review-checkpoint.json')|ConvertFrom-Json
 [CleanupMouse]::Resize($handle,1440,900)
 if(!(Find HistoryCloseTop -Id) -and !(Find VersionDetailsCloseTop -Id)){Click Presentations;Open-History}
 function Details($n){Click ('DetailsVersion:'+('{0}-V{1:000}' -f $pres,$n)) -Id;$null=Wait VersionDetailsCloseTop -Id}
 function Details-Text{
  $body=Wait VersionDetailsScrollBody -Id
  $c=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text)
  @($body.FindAll([Windows.Automation.TreeScope]::Descendants,$c)|ForEach-Object {$_.Current.Name})
 }
 function Assert-Readable{
  $text=Details-Text
  if($text -match 'SHA-?256|Version GUID|Immutable Version ID|USB:ISOLATED|Upload notes:|UNIQUE-CONTENT|[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}'){throw 'Internal technical information is visible'}
  if(!($text|Where-Object {$_ -like 'Speaker: *Sarah Mitchell*James Wilson*Ahmed Hassan*'})){throw 'Associated speakers are missing'}
  if(!($text|Where-Object {$_ -like 'Uploaded by: *'})){throw 'Readable uploader/unavailable field missing'}
 }
 function Input-Note($value){
  $x=Wait VersionReviewNote -Id
  if($VisualOnly){$x.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($value);return}
  Focus-Native
  $r=$x.Current.BoundingRectangle;$pt=[CleanupMouse+P]::new([int]($r.Left+$r.Width/2),[int]($r.Top+$r.Height/2))
  if([CleanupMouse]::GetAncestor([CleanupMouse]::WindowFromPoint($pt),2) -ne $handle){throw 'Review input is obstructed'}
  [void][CleanupMouse]::SetCursorPos($pt.X,$pt.Y);[CleanupMouse]::mouse_event(2,0,0,0,[UIntPtr]::Zero);[CleanupMouse]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
  [CleanupMouse]::keybd_event(0x11,0,0,[UIntPtr]::Zero)
  try{Key 0x41}finally{[CleanupMouse]::keybd_event(0x11,0,2,[UIntPtr]::Zero)}
  (New-Object -ComObject WScript.Shell).SendKeys($value);Start-Sleep -Milliseconds 300
  if($x.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -ne $value){throw 'Native note entry mismatch'}
 }
 function Assert-Decision($accepted,$note){
  $name=if($accepted){'Approved'}else{'Rejected'}
  $null=Wait ($name+' by: '+$expected.ReviewerName+' (Demo operator)')
  $text=Details-Text
  if(!($text|Where-Object {$_ -like ($name+' at: *')})){throw 'Persisted review timestamp missing'}
  $label=if($accepted){'Review note: '}else{'Reason: '}
  if(!($text|Where-Object {$_ -eq ($label+$note)})){throw 'Persisted note/reason missing'}
  Assert-Readable
 }
 $approval='Slides checked for audience readability.';$rejection='Please enlarge the charts before presenting.'
 if(!(Find VersionDetailsCloseTop -Id)){Details 3}
 if($RestartReviews){
  Assert-Decision $true $approval
  [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'version-details-approved-after-restart.png'))
  Click VersionDetailsCloseTop -Id;Details 2;Assert-Decision $false $rejection
  [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'version-details-rejected-after-restart.png'))
  Write-Output 'PASS: both persisted reviewer identities, decisions, timestamps and notes verified after restart; rejected Version Details left open.'
  return
 }
 Assert-Readable
 [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'version-details-simplified.png'))
 if($VisualOnly){Write-Output 'Visual-only inspection; no native review decisions executed.';return}
 Click VersionReviewOpen -Id
 & powershell.exe -NoProfile -File (Join-Path $PSScriptRoot 'verify-historical-ui.ps1') -ProcessId $ProcessId -FixtureRoot $FixtureRoot -Mode capture -VersionNumber 3 -Route version-details
 if($LASTEXITCODE -ne 0){throw 'Actual PowerPoint review failed'}
 Input-Note $approval;Click VersionReviewApprove -Id
 Assert-Decision $true $approval
 [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'version-details-approved.png'))
 Click VersionDetailsCloseTop -Id;Details 3;Assert-Decision $true $approval
 Click VersionDetailsCloseTop -Id;Details 2
 $c=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'VersionReviewReject')
 if((Root).FindFirst([Windows.Automation.TreeScope]::Descendants,$c).Current.IsEnabled){throw 'Reject is enabled without a reason'}
 Input-Note $rejection;Click VersionReviewReject -Id
 Assert-Decision $false $rejection
 [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'version-details-rejected.png'))
 Click VersionDetailsCloseTop -Id
 $text=(Root).FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text))|Where-Object {$_.Current.IsEnabled}|ForEach-Object {$_.Current.Name}
 if(!($text -contains 'Approved') -or !($text -contains 'Rejected')){throw 'Version History review badges did not refresh'}
 Details 2
 Write-Output 'PASS: native exact-version PowerPoint opening, approval, rejection, blank-reason protection, readable identities, reopen persistence and history badges.'
 return
}
function Assert-Cleanup{
 $body=Wait HistoryScrollBody -Id
 $c=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text)
 $names=@($body.FindAll([Windows.Automation.TreeScope]::Descendants,$c)|ForEach-Object {$_.Current.Name})
 if($names -match 'SHA-?256|USB:ISOLATED|Notes:'){throw 'Technical metadata leaked into main history listing'}
 $c=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'HistoryCloseFooter')
 if((Root).FindFirst([Windows.Automation.TreeScope]::Descendants,$c)){throw 'Footer Close still exists'}
 if(@($names|Where-Object {$_ -eq 'Current default'}).Count -ne 1){throw 'Current default badge repeated or missing'}
 foreach($n in 1..3){$suffix=('{0}-V{1:000}' -f $pres,$n);$open=Wait ('OpenVersion:'+$suffix) -Id;$details=Wait ('DetailsVersion:'+$suffix) -Id;if([Math]::Abs($open.Current.BoundingRectangle.Top-$details.Current.BoundingRectangle.Top) -gt 40){throw 'Action alignment exceeds two rows'}}
}
if(!(Find HistoryCloseTop -Id)){Click Presentations;Open-History}
foreach($size in @(@(1440,900),@(1366,768))){
 [CleanupMouse]::Resize($handle,$size[0],$size[1]);Start-Sleep -Milliseconds 500
 Assert-Cleanup
 [CleanupMouse]::Save($handle,(Join-Path $FixtureRoot ('history-cleanup-'+($size -join 'x')+'.png')))
}
[CleanupMouse]::Resize($handle,1440,900)
if($VisualOnly){Write-Output 'PASS: read-only visual assertions; native smoke not run.';exit}
# A real Tab focuses the scroll viewport: it must retain keyboard scrolling but
# must not draw the dotted focus adorner around the entire history body.
Click HistoryCloseTop -Id;Open-History;Key 9
[CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'history-cleanup-keyboard-focus.png'))
Click ('DetailsVersion:'+$pres+'-V002') -Id
$null=Wait 'Version v2 details'
$c=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text)
$all=(Root).FindAll([Windows.Automation.TreeScope]::Descendants,$c)|ForEach-Object {$_.Current.Name}
foreach($required in 'SHA-256:','Uploaded by / source: USB:ISOLATED','Upload notes: UNIQUE-CONTENT-HISTORY-V2'){if(!($all|Where-Object {$_.Contains($required)})){throw "Details lost metadata: $required"}}
[CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'history-cleanup-details.png'))
Click Close
Click ('DefaultVersion:'+$pres+'-V002') -Id;Click Confirm
$null=Wait ('Default presentation: v2 '+[char]0xB7+' Explicit selection')
Click ('DefaultVersion:'+$pres+'-V001') -Id;Click Confirm
$null=Wait ('Default presentation: v1 '+[char]0xB7+' Explicit selection')
Click HistoryCloseTop -Id;Open-History;Key 27
if(Find HistoryCloseTop -Id){throw 'Escape did not dismiss history'}
Open-History;Assert-Cleanup
Click ('OpenVersion:'+$pres+'-V003') -Id
& powershell.exe -NoProfile -File (Join-Path $PSScriptRoot 'verify-historical-ui.ps1') -ProcessId $ProcessId -FixtureRoot $FixtureRoot -Mode capture -VersionNumber 3 -Route cleanup
if($LASTEXITCODE -ne 0){throw 'Actual PowerPoint opening failed'}
Assert-Cleanup
[CleanupMouse]::Save($handle,(Join-Path $FixtureRoot 'history-cleanup-final.png'))
Write-Output 'PASS: main-list cleanup, two viewports, keyboard focus, detailed metadata, default promotion/restoration, danger X, Escape, exact v3 PowerPoint opening. History left open.'
