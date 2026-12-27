param([Parameter(Mandatory)][int]$ProcessId,[Parameter(Mandatory)][string]$FixtureRoot)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$p=Get-Process -Id $ProcessId
$handle=$p.MainWindowHandle
$manifest=Get-Content -Raw (Join-Path $FixtureRoot 'manifest.json') | ConvertFrom-Json
$checks=[Collections.Generic.List[string]]::new()
function Root { [Windows.Automation.AutomationElement]::FromHandle($handle) }
function Find($value,[switch]$Id,$Type) {
 $property=if($Id){[Windows.Automation.AutomationElement]::AutomationIdProperty}else{[Windows.Automation.AutomationElement]::NameProperty}
 $conditions=[Collections.Generic.List[Windows.Automation.Condition]]::new()
 $conditions.Add([Windows.Automation.PropertyCondition]::new($property,$value))
 if($Type){$conditions.Add([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,$Type))}
 $condition=if($conditions.Count -eq 1){$conditions[0]}else{[Windows.Automation.AndCondition]::new($conditions.ToArray())}
 (Root).FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
}
function Wait-Control($value,[switch]$Id,$Type) {
 for($i=0;$i -lt 100;$i++){ $x=Find $value -Id:$Id -Type $Type; if($x){return $x}; Start-Sleep -Milliseconds 100 }
 throw "Native control missing: $value"
}
function Invoke-Control($value,[switch]$Id) {
 $x=Wait-Control $value -Id:$Id -Type ([Windows.Automation.ControlType]::Button)
 if(!$x.Current.IsEnabled){throw "Disabled: $value"}
 $x.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
 Start-Sleep -Milliseconds 400
}
function Directory {
 if(Find 'Back to speakers' -Type ([Windows.Automation.ControlType]::Button)){ Invoke-Control 'Back to speakers' }
 else { Invoke-Control 'Speakers' }
 $null=Wait-Control ('Speaker:'+$manifest.SpeakerId) -Id
}
function Value($name){(Wait-Control $name -Type ([Windows.Automation.ControlType]::Edit)).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value}
function Verify-Editor($talk,$speakerId) {
 $null=Wait-Control 'Edit agenda item'
 $field=Wait-Control 'Presentation title' -Type ([Windows.Automation.ControlType]::Edit)
 if($field.Current.ItemStatus -ne $talk.TalkId){throw 'Wrong stable editor Talk ID'}
 if((Value 'Presentation title') -ne $talk.Title -or (Value 'Start time') -ne $talk.Start -or (Value 'End time') -ne $talk.End){throw 'Incorrect editor title or times'}
 $speaker=Wait-Control 'Existing speaker' -Type ([Windows.Automation.ControlType]::ComboBox)
 if($speaker.Current.ItemStatus -ne $speakerId){throw 'Wrong stable editor speaker ID'}
 foreach($entry in @(@('Hall',$talk.HallName),@('Session',$talk.SessionTitle))){
  $combo=Wait-Control $entry[0] -Type ([Windows.Automation.ControlType]::ComboBox)
  $selection=$combo.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
  if($selection.Count -ne 1 -or $selection[0].Current.Name -ne $entry[1]){throw "Incorrect editor context $($entry[0])"}
 }
 $day=Wait-Control 'Day' -Type ([Windows.Automation.ControlType]::ComboBox)
 if(!$day.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()[0].Current.Name.StartsWith($talk.DayLabel)){throw 'Wrong editor day'}
 $checks.Add('Direct existing Agenda editor populated: '+$talk.TalkId+' / '+$speakerId)
 Invoke-Control 'Cancel'
}
function Verify-History($talk){
 $context=Wait-Control ('HistoryContext:'+$talk.TalkId+':'+$talk.PresentationId) -Id
 if([string]::IsNullOrWhiteSpace($context.Current.ItemStatus)){throw 'Fixture versions absent'}
 $checks.Add('Direct talk-specific Version History: '+$talk.TalkId)
 Invoke-Control 'Close'
}
function Select-Filter($name,$prefix){
 $combo=Wait-Control $name -Type ([Windows.Automation.ControlType]::ComboBox)
 $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 Start-Sleep -Milliseconds 200
 $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ListItem)
 $option=$combo.FindAll([Windows.Automation.TreeScope]::Descendants,$condition)|Where-Object {$_.Current.Name.StartsWith($prefix)}|Select-Object -First 1
 if(!$option){throw "Filter option missing $name / $prefix"}
 $option.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
 $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
 Start-Sleep -Milliseconds 300
}
Directory
& (Join-Path $PSScriptRoot 'capture-speakers.ps1') -ProcessId $ProcessId -OutputFile (Join-Path $FixtureRoot 'cards-1440x900.png') -SpeakerId $manifest.SpeakerId
$edit=Wait-Control ('EditSpeakerAgenda:'+$manifest.SpeakerId) -Id
$open=Wait-Control ('OpenSpeakerPresentations:'+$manifest.SpeakerId) -Id
$a=$edit.Current.BoundingRectangle; $b=$open.Current.BoundingRectangle
if([Math]::Abs($a.Top-$b.Top) -gt 1 -or [Math]::Abs($a.Height-32) -gt 1 -or $b.Left-$a.Right -lt 7){throw 'Card actions do not fit the same 32px row with an 8px gap'}
$checks.Add('Two card actions fit on one 32px row inside the padded card body')
if(Find 'Select speaker' -Type ([Windows.Automation.ControlType]::Button)){throw 'Old Select speaker button remains'}
Invoke-Control ('Speaker:'+$manifest.SpeakerId) -Id
$null=Wait-Control 'Back to speakers'
$checks.Add('Speaker name opens preserved Details')
Directory
Invoke-Control ('EditSpeakerAgenda:'+$manifest.SingleSpeakerId) -Id
Verify-Editor $manifest.Single $manifest.SingleSpeakerId
Directory
Invoke-Control ('OpenSpeakerPresentations:'+$manifest.SingleSpeakerId) -Id
Verify-History $manifest.Single
$targets=@($manifest.Talks[0],($manifest.Talks|Where-Object SessionId -ne $manifest.Talks[0].SessionId|Select-Object -First 1))
foreach($action in @('EditSpeakerAgenda:','OpenSpeakerPresentations:')){
 foreach($talk in $targets){
  Directory
  Invoke-Control ($action+$manifest.SpeakerId) -Id
  $null=Wait-Control 'Choose a talk'
  if($action -eq 'EditSpeakerAgenda:' -and $talk.TalkId -eq $targets[0].TalkId){
   & (Join-Path $PSScriptRoot 'capture-speakers.ps1') -ProcessId $ProcessId -OutputFile (Join-Path $FixtureRoot 'talk-chooser-1440x900.png') -CurrentState
   Invoke-Control 'Cancel'
   $checks.Add('Canceling multi-talk choice returns without executing an action')
   Invoke-Control ($action+$manifest.SpeakerId) -Id
  }
  Invoke-Control ('ChooseTalk:'+$talk.TalkId) -Id
  if($action -eq 'EditSpeakerAgenda:'){Verify-Editor $talk $manifest.SpeakerId}else{Verify-History $talk}
 }
}
Directory
Select-Filter 'Session filter' $manifest.Missing.SessionTitle
Invoke-Control ('OpenSpeakerPresentations:'+$manifest.MissingSpeakerId) -Id
$choice=Wait-Control 'UploadTalkChoice' -Id
if($choice.Current.ItemStatus -ne ('Selected talk '+$manifest.Missing.TalkId)){throw 'Missing presentation upload context is wrong'}
$checks.Add('Filtered single missing presentation opens existing Upload with exact Talk ID')
Invoke-Control 'Close'
Directory
$condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Edit)
$search=(Root).FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
$search.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('No such fictional speaker')
$null=Wait-Control 'No results found'
$search.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('')
$checks.Add('Existing search and session filters still operate')
$checks|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $FixtureRoot 'card-action-results.json')
$p.CloseMainWindow()|Out-Null
if(!$p.WaitForExit(10000)){throw 'Acceptance window did not close gracefully'}
$invariance=Get-Content -Raw (Join-Path $FixtureRoot 'navigation-invariance.json')|ConvertFrom-Json
if(!$invariance.Unchanged){throw 'Opening or canceling actions modified stored talk/presentation state or files'}
$checks.Add('SQLite schedules, associations, versions, approvals, defaults and file hashes unchanged')
$checks|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $FixtureRoot 'card-action-results.json')
$checks
