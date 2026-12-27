param([Parameter(Mandatory)][int]$ProcessId,[Parameter(Mandatory)][string]$FixtureRoot,[switch]$ResumeAfterSave)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class FullAppMouse{
 [StructLayout(LayoutKind.Sequential)]public struct R{public int L,T,Right,Bottom;}
 [DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")]public static extern void mouse_event(uint f,uint x,uint y,uint d,UIntPtr e);
 [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out R r);
 [DllImport("user32.dll")]public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int height,bool draw);
 public static void Resize(IntPtr h,int delta){R r;GetWindowRect(h,out r);MoveWindow(h,r.L,r.T,r.Right-r.L+delta,r.Bottom-r.T,true);}
}
'@
$p=Get-Process -Id $ProcessId
if([IO.Path]::GetFileName($p.Path) -ne 'AVSystem.Desktop.exe'){throw 'Acceptance must run against the real desktop executable'}
$handle=$p.MainWindowHandle
$checks=[Collections.Generic.List[string]]::new()
function Root{[Windows.Automation.AutomationElement]::FromHandle($handle)}
function Find($value,[switch]$Id,$Type){
 $prop=if($Id){[Windows.Automation.AutomationElement]::AutomationIdProperty}else{[Windows.Automation.AutomationElement]::NameProperty}
 $conditions=[Collections.Generic.List[Windows.Automation.Condition]]::new()
 $conditions.Add([Windows.Automation.PropertyCondition]::new($prop,$value))
 if($Type){$conditions.Add([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,$Type))}
 $condition=if($conditions.Count -eq 1){$conditions[0]}else{[Windows.Automation.AndCondition]::new($conditions.ToArray())}
 (Root).FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
}
function Wait($value,[switch]$Id,$Type){for($i=0;$i -lt 150;$i++){$x=Find $value -Id:$Id -Type $Type;if($x){return $x};Start-Sleep -Milliseconds 100};throw "Visible UI missing: $value"}
function Click($value,[switch]$Id,[switch]$RaceResize){
 $x=Wait $value -Id:$Id -Type ([Windows.Automation.ControlType]::Button)
 if(!$x.Current.IsEnabled){
  $property=if($Id){[Windows.Automation.AutomationElement]::AutomationIdProperty}else{[Windows.Automation.AutomationElement]::NameProperty}
  $condition=[Windows.Automation.PropertyCondition]::new($property,$value)
  $x=(Root).FindAll([Windows.Automation.TreeScope]::Descendants,$condition)|Where-Object {$_.Current.ControlType -eq [Windows.Automation.ControlType]::Button -and $_.Current.IsEnabled}|Select-Object -Last 1
 }
 if(!$x.Current.IsEnabled -or $x.Current.IsOffscreen){throw "Button not actionable: $value"}
 $r=$x.Current.BoundingRectangle
 [FullAppMouse]::SetForegroundWindow($handle)|Out-Null
 Start-Sleep -Milliseconds 100
 if([FullAppMouse]::GetForegroundWindow() -ne $handle){throw 'The target application did not acquire foreground focus; refusing to click a different window'}
 [FullAppMouse]::SetCursorPos([int]($r.Left+$r.Width/2),[int]($r.Top+$r.Height/2))|Out-Null
 [FullAppMouse]::mouse_event(2,0,0,0,[UIntPtr]::Zero);[FullAppMouse]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
 if($RaceResize){Start-Sleep -Milliseconds 30;[FullAppMouse]::Resize($handle,-8);Start-Sleep -Milliseconds 30;[FullAppMouse]::Resize($handle,8)}
 Start-Sleep -Milliseconds 500
}
function Directory{Click 'Speakers';$null=Wait 'Speaker:EVT-2026-042-SPK-01' -Id}
function Capture($file,$caption){& (Join-Path $PSScriptRoot 'capture-speakers.ps1') -ProcessId $ProcessId -OutputFile (Join-Path $FixtureRoot $file) -CurrentState -ExpectedCaption $caption}
function Editor($talk){
 $null=Wait 'Edit agenda item'
 $field=Wait 'Presentation title' -Type ([Windows.Automation.ControlType]::Edit)
 if($field.Current.ItemStatus -ne $talk){throw 'Incorrect editor stable Talk ID'}
}
function Verify-History($talk){
 $context=Wait ('HistoryContext:'+$talk+':'+$talk+'-PRES-01') -Id
 if([string]::IsNullOrEmpty($context.Current.ItemStatus)){throw 'Expected registered versions absent'}
 $null=Wait 'Default presentation: None'
}
$runtime=(Root).Current.ItemStatus
if(!$runtime.Contains('StaticBuild=True') -or !$runtime.Contains('Provider=Static') -or !$runtime.Contains($FixtureRoot)){throw "Unexpected runtime context: $runtime"}
$checks.Add('Actual executable: '+$p.Path+'; PID='+$ProcessId+'; '+$runtime)
if(!$ResumeAfterSave){
Directory
& (Join-Path $PSScriptRoot 'capture-speakers.ps1') -ProcessId $ProcessId -OutputFile (Join-Path $FixtureRoot 'speakers-cards.png')
Click 'EditSpeakerAgenda:EVT-2026-042-SPK-04' -Id -RaceResize
Editor 'EVT-2026-042-TALK-04'
Capture 'actual-edit-agenda.png' 'Edit agenda item'
[FullAppMouse]::Resize($handle,-8);Start-Sleep -Milliseconds 300;Editor 'EVT-2026-042-TALK-04';[FullAppMouse]::Resize($handle,8)
$checks.Add('Single-talk Edit agenda: actual mouse click, visible editor, stable Talk ID, survives window resize')
$start=Wait 'Start time' -Type ([Windows.Automation.ControlType]::Edit)
$end=Wait 'End time' -Type ([Windows.Automation.ControlType]::Edit)
$start.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('11:06')
$end.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('11:21')
Click 'Save locally only'
if(Find 'Edit agenda item'){throw 'Editor failed to save; inspect validation error'}
$null=Wait '11:06'
$checks.Add('Actual local-only save updated TALK-04 to 11:06-11:21')
}else{
 $checks.Add('Resumed after verified actual local-only save of TALK-04 to 11:06-11:21; existing editor screenshot preserved')
}
Directory
Click 'OpenSpeakerPresentations:EVT-2026-042-SPK-04' -Id -RaceResize
Verify-History 'EVT-2026-042-TALK-04'
Capture 'actual-version-history.png' 'Default presentation: None'
$checks.Add('Single-talk Open presentations: visible registered Version History and current default')
Click 'View details'
$null=Wait 'Version v1 details'
$approve=Wait 'Approve' -Type ([Windows.Automation.ControlType]::Button)
$reject=Wait 'Reject' -Type ([Windows.Automation.ControlType]::Button)
$review=Wait 'Open for review' -Type ([Windows.Automation.ControlType]::Button)
if($approve.Current.IsEnabled){throw 'Antivirus-pending fixture must not be approvable'}
Capture 'actual-review-actions.png' 'Version v1 details'
$checks.Add('Existing review/approval/rejection actions exposed; antivirus-pending approval correctly disabled')
Click 'Close'
Click 'Close'
Directory
Click 'EditSpeakerAgenda:EVT-2026-042-SPK-01' -Id
$null=Wait 'Choose a talk'
[FullAppMouse]::Resize($handle,-8);Start-Sleep -Milliseconds 250
if(!(Find 'Choose a talk')){throw 'Chooser lost during shell resize'}
[FullAppMouse]::Resize($handle,8)
Capture 'actual-talk-chooser.png' 'Choose a talk'
Click 'Cancel'
if(Find 'Choose a talk'){throw 'Cancel did not close chooser'}
Click 'EditSpeakerAgenda:EVT-2026-042-SPK-01' -Id
$null=Wait 'Choose a talk'
Click 'ChooseTalk:EVT-2026-042-TALK-02' -Id
Editor 'EVT-2026-042-TALK-02'
$speaker=Wait 'Existing speaker' -Type ([Windows.Automation.ControlType]::ComboBox)
if($speaker.Current.ItemStatus -ne 'EVT-2026-042-SPK-01'){throw 'Editor selected a different co-speaker'}
Capture 'actual-multi-edit-agenda.png' 'Edit agenda item'
Click 'Cancel'
$checks.Add('Multi-talk Edit agenda: chooser, cancel, chosen TALK-02, correct co-speaker editor')
Directory
Click 'OpenSpeakerPresentations:EVT-2026-042-SPK-01' -Id
$null=Wait 'Choose a talk'
Click 'ChooseTalk:EVT-2026-042-TALK-02' -Id
Verify-History 'EVT-2026-042-TALK-02'
Capture 'actual-multi-version-history.png' 'Default presentation: None'
Click 'Close'
$checks.Add('Multi-talk Open presentations: selected TALK-02 opens its own registered versions')
Directory
Click 'OpenSpeakerPresentations:EVT-2026-042-SPK-01' -Id
$null=Wait 'Choose a talk'
Click 'ChooseTalk:EVT-2026-042-TALK-01' -Id
$choice=Wait 'UploadTalkChoice' -Id
if($choice.Current.ItemStatus -ne 'Selected talk EVT-2026-042-TALK-01'){throw 'Upload preselection is wrong'}
Capture 'actual-upload-preselection.png' 'Upload a new presentation version'
Click 'Close'
$checks.Add('Missing presentation: existing Upload modal opens with exact TALK-01 and agenda context')
Directory
$checks|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $FixtureRoot 'actual-mouse-results.json')
$checks
