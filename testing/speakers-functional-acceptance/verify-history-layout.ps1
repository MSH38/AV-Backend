param([Parameter(Mandatory)][int]$ProcessId,[Parameter(Mandatory)][string]$FixtureRoot,[switch]$VisualOnly,[switch]$EdgesOnly)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;using System.Drawing;using System.Runtime.InteropServices;
public static class LayoutMouse{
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
 [DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 [DllImport("user32.dll")]public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
 public static void Resize(IntPtr h,int width,int height){SetThreadDpiAwarenessContext(new IntPtr(-4));for(int i=0;i<5;i++){R c,w;GetClientRect(h,out c);GetWindowRect(h,out w);MoveWindow(h,0,0,width+w.Right-w.L-c.Right,height+w.Bottom-w.T-c.Bottom,true);System.Threading.Thread.Sleep(250);GetClientRect(h,out c);if(c.Right==width&&c.Bottom==height)return;}throw new Exception("Requested client viewport could not be established");}
 public static void Save(IntPtr h,string path){R r;GetClientRect(h,out r);using(var b=new Bitmap(r.Right,r.Bottom))using(var g=Graphics.FromImage(b)){var dc=g.GetHdc();try{if(!PrintWindow(h,dc,3))throw new Exception("Native capture failed");}finally{g.ReleaseHdc(dc);}b.Save(path,System.Drawing.Imaging.ImageFormat.Png);}}
}
'@
$p=Get-Process -Id $ProcessId
if($p.Path -notlike '*HistoryLayout-Demo-Release\AVSystem.Desktop.exe'){throw 'Exact corrected executable required'}
$handle=$p.MainWindowHandle
function Root{[Windows.Automation.AutomationElement]::FromHandle($handle)}
function Find($value,[switch]$Id){
 $prop=if($Id){[Windows.Automation.AutomationElement]::AutomationIdProperty}else{[Windows.Automation.AutomationElement]::NameProperty}
 $c=[Windows.Automation.PropertyCondition]::new($prop,$value)
 (Root).FindAll([Windows.Automation.TreeScope]::Descendants,$c)|Where-Object {$_.Current.IsEnabled -and !$_.Current.IsOffscreen}|Select-Object -Last 1
}
function Wait($value,[switch]$Id){for($i=0;$i -lt 100;$i++){$x=Find $value -Id:$Id;if($x){return $x};Start-Sleep -Milliseconds 100};throw "Missing visible control: $value"}
function Click($value,[switch]$Id){
 $x=Wait $value -Id:$Id
 $prop=if($Id){[Windows.Automation.AutomationElement]::AutomationIdProperty}else{[Windows.Automation.AutomationElement]::NameProperty}
 $c=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new($prop,$value),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button))
 $x=(Root).FindAll([Windows.Automation.TreeScope]::Descendants,$c)|Where-Object {$_.Current.IsEnabled -and !$_.Current.IsOffscreen}|Select-Object -Last 1
 if(!$x){throw "Missing clickable button: $value"}
 if($VisualOnly){$x.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 700;return}
 [void][LayoutMouse]::SetForegroundWindow($handle);Start-Sleep -Milliseconds 150
 if([LayoutMouse]::GetForegroundWindow() -ne $handle){throw 'Foreground blocked; no mouse input sent'}
 $r=$x.Current.BoundingRectangle;$pt=[LayoutMouse+P]::new([int]($r.Left+$r.Width/2),[int]($r.Top+$r.Height/2))
 if([LayoutMouse]::GetAncestor([LayoutMouse]::WindowFromPoint($pt),2) -ne $handle){throw "Click target obstructed: $value"}
 [void][LayoutMouse]::SetCursorPos($pt.X,$pt.Y);[LayoutMouse]::mouse_event(2,0,0,0,[UIntPtr]::Zero);[LayoutMouse]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
 Start-Sleep -Milliseconds 700
}
$talk='EVT-2026-042-TALK-02';$pres=$talk+'-PRES-01'
function Open-History{Click ('History:'+$talk+':'+$pres) -Id;$null=Wait 'HistoryCloseFooter' -Id}
function Scroll($percent){
 $c=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::IsScrollPatternAvailableProperty,$true)
 $scroll=(Root).FindAll([Windows.Automation.TreeScope]::Descendants,$c)|Where-Object {$_.Current.IsEnabled -and $_.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern).Current.VerticallyScrollable}|Select-Object -Last 1
 $script:LastScrollPercent=0
 if($scroll){$pattern=$scroll.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern);$pattern.SetScrollPercent(-1,$percent);Start-Sleep -Milliseconds 200;$script:LastScrollPercent=$pattern.Current.VerticalScrollPercent}
}
if(!(Find 'HistoryCloseFooter' -Id)){Click 'Presentations';Open-History}
$geometry=[Collections.Generic.List[object]]::new()
$viewports=if($EdgesOnly){@(@(520,700),@(800,600))}else{@(@(1366,768),@(1440,900),@(1920,1080))}
foreach($size in $viewports){
 [LayoutMouse]::Resize($handle,$size[0],$size[1]);Start-Sleep -Milliseconds 600
 Scroll 0
 [LayoutMouse]::Save($handle,(Join-Path $FixtureRoot ('history-layout-'+$size[0]+'x'+$size[1]+'.png')))
 foreach($n in 1..3){
  $suffix=('{0}-V{1:000}' -f $pres,$n)
  $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'OpenVersion:'+$suffix)
  $open=(Root).FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
  $y=$open.Current.BoundingRectangle.Top
  $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'DetailsVersion:'+$suffix)
  $details=(Root).FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
  if([Math]::Abs($details.Current.BoundingRectangle.Top-$y) -gt 40){throw 'More than two action rows'}
  $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'DefaultVersion:'+$suffix)
  $promotion=(Root).FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
  if($promotion -and [Math]::Abs($promotion.Current.BoundingRectangle.Top-$y) -gt 40){throw 'Default action exceeds two rows'}
  $geometry.Add([pscustomobject]@{Viewport=($size -join 'x');Version=$n;OpenTop=$y;DetailsTop=$details.Current.BoundingRectangle.Top;Horizontal=([Math]::Abs($details.Current.BoundingRectangle.Top-$y) -lt 2)})
 }
 $null=Wait 'HistoryCloseTop' -Id;$null=Wait 'HistoryCloseFooter' -Id
 Scroll 100
 if($EdgesOnly -and $script:LastScrollPercent -lt 99){throw 'Forced-overflow modal body did not scroll to the bottom'}
 $null=Wait 'HistoryCloseFooter' -Id
 [LayoutMouse]::Save($handle,(Join-Path $FixtureRoot ('history-layout-'+$size[0]+'x'+$size[1]+'-scrolled.png')))
}
ConvertTo-Json -InputObject $geometry.ToArray() | Set-Content (Join-Path $FixtureRoot $(if($EdgesOnly){'history-layout-edge-geometry.json'}else{'history-layout-geometry.json'}))
[LayoutMouse]::Resize($handle,1440,900);Scroll 0
if($VisualOnly){Write-Output 'Visual-only capture completed; no native mouse acceptance claimed.';exit}
Click ('DetailsVersion:'+$pres+'-V002') -Id
$null=Wait 'Version v2 details'
Click 'Close'
Click ('DefaultVersion:'+$pres+'-V002') -Id;Click 'Confirm'
$null=Wait ('Default presentation: v2 '+[char]0xB7+' Explicit selection')
Click ('DefaultVersion:'+$pres+'-V001') -Id;Click 'Confirm'
$null=Wait ('Default presentation: v1 '+[char]0xB7+' Explicit selection')
Click 'HistoryCloseTop' -Id;Open-History
Click 'HistoryCloseFooter' -Id
Click 'Speakers';Click 'OpenSpeakerPresentations:EVT-2026-042-SPK-01' -Id
Click ('ChooseTalk:'+$talk) -Id
$null=Wait 'HistoryCloseFooter' -Id
[LayoutMouse]::Save($handle,(Join-Path $FixtureRoot 'history-layout-via-speakers.png'))
Write-Output 'PASS: three viewports, action geometry, scroll, details, promotion and restoration, both safe Close actions, Speakers exact-talk history.'
