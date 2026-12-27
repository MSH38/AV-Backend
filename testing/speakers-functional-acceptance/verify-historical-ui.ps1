param([Parameter(Mandatory)][int]$ProcessId,[Parameter(Mandatory)][string]$FixtureRoot,[ValidateSet('open','resume','capture','promote','restart')][string]$Mode='open',[int]$VersionNumber,[string]$Route)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;using System.Drawing;using System.Runtime.InteropServices;
public static class HistoryMouse{
 [DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")]public static extern void mouse_event(uint f,uint x,uint y,uint d,UIntPtr e);
 [StructLayout(LayoutKind.Sequential)]public struct R{public int L,T,Right,Bottom;}
 [DllImport("user32.dll")]public static extern bool GetClientRect(IntPtr h,out R r);
 [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out R r);
 [DllImport("user32.dll")]public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int height,bool draw);
 public static void Resize(IntPtr h){R c,w;GetClientRect(h,out c);GetWindowRect(h,out w);MoveWindow(h,0,0,1440+w.Right-w.L-c.Right,900+w.Bottom-w.T-c.Bottom,true);}
 [DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 public static void Save(IntPtr h,string path){R r;GetClientRect(h,out r);using(var b=new Bitmap(r.Right,r.Bottom))using(var g=Graphics.FromImage(b)){var dc=g.GetHdc();try{if(!PrintWindow(h,dc,3))throw new Exception("PowerPoint capture failed");}finally{g.ReleaseHdc(dc);}b.Save(path,System.Drawing.Imaging.ImageFormat.Png);}}
}
'@
$p=Get-Process -Id $ProcessId
if([IO.Path]::GetFileName($p.Path) -ne 'AVSystem.Desktop.exe'){throw 'Actual desktop executable required'}
$handle=$p.MainWindowHandle
$manifest=Get-Content -Raw (Join-Path $FixtureRoot 'historical-fixture.json')|ConvertFrom-Json
$evidence=[Collections.Generic.List[object]]::new()
function Restore-Evidence($items){foreach($saved in $items){if($saved.Route){$evidence.Add($saved)}elseif($saved.value){Restore-Evidence $saved.value}else{throw 'Invalid saved evidence'}}}
if($Mode -in @('resume','capture')){$savedEvidence=Get-Content -Raw (Join-Path $FixtureRoot 'powerpoint-open-evidence.json')|ConvertFrom-Json;Restore-Evidence $savedEvidence}
function Root{[Windows.Automation.AutomationElement]::FromHandle($handle)}
function Find($value,[switch]$Id,$Type){
 $prop=if($Id){[Windows.Automation.AutomationElement]::AutomationIdProperty}else{[Windows.Automation.AutomationElement]::NameProperty}
 $conditions=[Collections.Generic.List[Windows.Automation.Condition]]::new();$conditions.Add([Windows.Automation.PropertyCondition]::new($prop,$value))
 if($Type){$conditions.Add([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,$Type))}
 $condition=if($conditions.Count -eq 1){$conditions[0]}else{[Windows.Automation.AndCondition]::new($conditions.ToArray())}
 $all=(Root).FindAll([Windows.Automation.TreeScope]::Descendants,$condition)
 $enabled=$all|Where-Object {$_.Current.IsEnabled}|Select-Object -Last 1
 if($enabled){return $enabled};$all|Select-Object -Last 1
}
function Wait($value,[switch]$Id,$Type){for($i=0;$i -lt 120;$i++){$x=Find $value -Id:$Id -Type $Type;if($x){return $x};Start-Sleep -Milliseconds 100};throw "Control unavailable: $value"}
function Reveal($value,[switch]$Id){
 $x=Wait $value -Id:$Id
 if(!$x.Current.IsOffscreen){return $x}
 try{$x.GetCurrentPattern([Windows.Automation.ScrollItemPattern]::Pattern).ScrollIntoView();Start-Sleep -Milliseconds 250}catch{}
 if(!$x.Current.IsOffscreen){return $x}
 $c=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::IsScrollPatternAvailableProperty,$true)
 $scroll=(Root).FindAll([Windows.Automation.TreeScope]::Descendants,$c)|Where-Object {$_.Current.IsEnabled -and $_.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern).Current.VerticallyScrollable}|Select-Object -Last 1
 if(!$scroll){throw "Offscreen control has no scrollable modal: $value"}
 foreach($percent in @(0,25,50,75,100)){$scroll.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern).SetScrollPercent(-1,$percent);Start-Sleep -Milliseconds 200;$x=Find $value -Id:$Id;if(!$x.Current.IsOffscreen){return $x}}
 throw "Unable to reveal $value"
}
function Click($value,[switch]$Id,[switch]$DisabledProbe){
 $x=Reveal $value -Id:$Id
 if(!$x.Current.IsEnabled -and !$DisabledProbe){throw "Action is disabled: $value / $($x.Current.ItemStatus)"}
 [HistoryMouse]::SetForegroundWindow($handle)|Out-Null
 Start-Sleep -Milliseconds 150
 if([HistoryMouse]::GetForegroundWindow() -ne $handle){throw 'Interactive desktop/foreground unavailable; no native mouse input sent'}
 $r=$x.Current.BoundingRectangle
 [HistoryMouse]::SetCursorPos([int]($r.Left+$r.Width/2),[int]($r.Top+$r.Height/2))|Out-Null
 [HistoryMouse]::mouse_event(2,0,0,0,[UIntPtr]::Zero);[HistoryMouse]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
 Start-Sleep -Milliseconds 600
}
function History-FromTable($talk,$presentation){Click 'Presentations';$null=Wait ('History:'+$talk+':'+$presentation) -Id;Click ('History:'+$talk+':'+$presentation) -Id;$null=Wait ('HistoryContext:'+$talk+':'+$presentation) -Id}
function Snapshot($file,$default){& (Join-Path $PSScriptRoot 'capture-speakers.ps1') -ProcessId $ProcessId -OutputFile (Join-Path $FixtureRoot $file) -CurrentState -ExpectedCaption ('Default presentation: v'+$default+' '+[char]0xB7+' Explicit selection')}
function Open-Exact($version,$route){
 $id='OpenVersion:'+$version.StableVersionId
 for($i=0;$i -lt 100;$i++){$button=Wait $id -Id;if($button.Current.IsEnabled){break};Start-Sleep -Milliseconds 100}
 if(!$button.Current.IsEnabled){throw "Safe fixture is unavailable: $($button.Current.ItemStatus)"}
 if(Get-Process POWERPNT -ErrorAction SilentlyContinue){throw 'Existing PowerPoint session must remain protected'}
 Click $id -Id
 & powershell.exe -NoProfile -File $PSCommandPath -ProcessId $ProcessId -FixtureRoot $FixtureRoot -Mode capture -VersionNumber $version.VersionNumber -Route $route
 if($LASTEXITCODE -ne 0){throw 'PowerPoint capture verification failed'}
 for($i=0;$i -lt 240 -and (Get-Process POWERPNT -ErrorAction SilentlyContinue);$i++){Start-Sleep -Milliseconds 250}
 if(Get-Process POWERPNT -ErrorAction SilentlyContinue){throw 'PowerPoint is still closing; no next review will be launched'}
}
function Capture-Exact($version,$route){
 $pp=$null;$deck=$null
 for($i=0;$i -lt 100;$i++){
  try{$pp=[Runtime.InteropServices.Marshal]::GetActiveObject('PowerPoint.Application');if($pp.Presentations.Count -gt 0){$deck=$pp.Presentations.Item(1);break}}catch{}
  Start-Sleep -Milliseconds 150
 }
 if(!$deck){throw 'PowerPoint did not actually open a presentation'}
 if($pp.SlideShowWindows.Count -ne 0){throw 'A live slideshow is present; do not interrupt it'}
 $path=$deck.FullName
 if([IO.Path]::GetFileName($path) -ne ('review-v'+$version.VersionNumber+'.pptx') -or $path -notlike '*Technite-Review-*'){throw "Unexpected file opened: $path"}
 $content=''
 foreach($slide in $deck.Slides){foreach($shape in $slide.Shapes){if($shape.HasTextFrame -eq -1 -and $shape.TextFrame.HasText -eq -1){$content+=$shape.TextFrame.TextRange.Text}}}
 if(!$content.Contains($version.Marker)){throw 'PowerPoint content does not match the requested historical version'}
 $hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
 if(!$hash.Equals($version.ChecksumSha256,[StringComparison]::OrdinalIgnoreCase)){throw 'Opened review copy hash mismatch'}
 if(!((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReadOnly)){throw 'Review copy is not read-only'}
 $officeWindow=Get-Process POWERPNT | Where-Object {$_.MainWindowTitle -like ('review-v'+$version.VersionNumber+'.pptx*')} | Select-Object -First 1
 if(!$officeWindow -or $officeWindow.MainWindowHandle -eq 0){throw 'Verified PowerPoint document has no visible window'}
 [HistoryMouse]::Save($officeWindow.MainWindowHandle,(Join-Path $FixtureRoot ('powerpoint-'+$route+'-v'+$version.VersionNumber+'.png')))
 $item=[pscustomobject]@{Route=$route;VersionId=$version.Id;StableVersionId=$version.StableVersionId;Version=$version.VersionNumber;OpenedFile=$path;Sha256=$hash;ReadOnly=$true;PowerPointReadOnly=$deck.ReadOnly;Content=$content;WindowCaption=$pp.Caption}
 $evidence.Add($item)
 ConvertTo-Json -InputObject $evidence.ToArray() -Depth 6|Set-Content -LiteralPath (Join-Path $FixtureRoot 'powerpoint-open-evidence.json')
 $deck.Close();if($pp.Presentations.Count -eq 0){$pp.Quit()}
 [void][Runtime.InteropServices.Marshal]::ReleaseComObject($deck);[void][Runtime.InteropServices.Marshal]::ReleaseComObject($pp)
 $existing=$null;$deck=$null;$pp=$null;$slide=$null;$shape=$null
 [GC]::Collect();[GC]::WaitForPendingFinalizers();[GC]::Collect();[GC]::WaitForPendingFinalizers()
 Write-Output ('ACTUAL PowerPoint verified: '+$version.StableVersionId+' / '+$version.Marker)
}
if($Mode -eq 'capture'){Capture-Exact ($manifest.Versions|Where-Object VersionNumber -eq $VersionNumber) $Route;exit}
if($Mode -in @('open','resume')){
 [HistoryMouse]::Resize($handle);Start-Sleep -Milliseconds 500
 if($Mode -eq 'open'){History-FromTable $manifest.TalkId $manifest.PresentationId}
 foreach($v in $manifest.Versions|Sort-Object VersionNumber){if(!($evidence|Where-Object {$_.Route -eq 'presentations' -and $_.VersionId -eq $v.Id})){Open-Exact $v 'presentations'}}
 Snapshot 'historical-versions-default-v2.png' 2
 Click 'Close';Click 'Speakers';Click ('OpenSpeakerPresentations:'+$manifest.SpeakerId) -Id
 $null=Wait 'Choose a talk';Click ('ChooseTalk:'+$manifest.TalkId) -Id
 $null=Wait ('HistoryContext:'+$manifest.TalkId+':'+$manifest.PresentationId) -Id
 Open-Exact ($manifest.Versions|Where-Object VersionNumber -eq 1) 'speakers'
 Snapshot 'historical-via-speakers.png' 2
 Click 'Close'
 History-FromTable $manifest.UnsafeTalkId $manifest.UnsafePresentationId
 $blocked=[Collections.Generic.List[object]]::new()
 foreach($unsafe in $manifest.Unsafe){
  $id='OpenVersion:'+$unsafe.StableVersionId
  for($i=0;$i -lt 100;$i++){$x=Wait $id -Id;if($x.Current.ItemStatus -and !$x.Current.ItemStatus.Contains('Checking')){break};Start-Sleep -Milliseconds 100}
  if($x.Current.IsEnabled){throw "Unsafe fixture is enabled: $($unsafe.Kind)"}
  if([string]::IsNullOrWhiteSpace($x.Current.ItemStatus)){throw 'Missing actual ineligibility reason'}
  Click $id -Id -DisabledProbe
  if(Get-Process POWERPNT -ErrorAction SilentlyContinue){throw 'Unsafe click launched PowerPoint'}
  $blocked.Add([pscustomobject]@{Kind=$unsafe.Kind;VersionId=$unsafe.Id;Enabled=$x.Current.IsEnabled;ActualReason=$x.Current.ItemStatus})
 }
 $blocked|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $FixtureRoot 'unsafe-ui-results.json')
 & (Join-Path $PSScriptRoot 'capture-speakers.ps1') -ProcessId $ProcessId -OutputFile (Join-Path $FixtureRoot 'unsafe-version-history.png') -CurrentState -ExpectedCaption 'Default presentation: None'
 Click 'Close'
 History-FromTable $manifest.TalkId $manifest.PresentationId
 Write-Output 'Historical and unsafe native opening acceptance completed; explicit default must still be v2.'
}elseif($Mode -eq 'promote'){
 $v=$manifest.Versions|Where-Object VersionNumber -eq 1
 $null=Wait ('HistoryContext:'+$manifest.TalkId+':'+$manifest.PresentationId) -Id
 Click ('DetailsVersion:'+$v.StableVersionId) -Id
 $null=Wait 'Version v1 details';Click 'Approve'
 $null=Wait ('DefaultVersion:'+$v.StableVersionId) -Id
 Click ('DefaultVersion:'+$v.StableVersionId) -Id
 $null=Wait 'Promote version 1?';Click 'Confirm'
 $null=Wait ('Default presentation: v1 '+[char]0xB7+' Explicit selection')
 Snapshot 'historical-explicit-default-v1.png' 1
 Write-Output 'Explicit native approval and promotion of older v1 completed.'
}else{
 [HistoryMouse]::Resize($handle);Start-Sleep -Milliseconds 500
 History-FromTable $manifest.TalkId $manifest.PresentationId
 $null=Wait ('Default presentation: v1 '+[char]0xB7+' Explicit selection')
 foreach($v in $manifest.Versions){$null=Wait ('OpenVersion:'+$v.StableVersionId) -Id}
 Snapshot 'historical-after-restart.png' 1
 Write-Output 'Restart verified: all three immutable versions remain, with explicit default v1. History left open.'
}
