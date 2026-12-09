$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'native-audit.ps1') -Phase Probe
function SelectChoice([string]$comboName,[string]$option) {
 $combo=Find $comboName 'ComboBox'
 $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 Start-Sleep -Milliseconds 120
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$option)
 $choices=$root.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition)
 $selected=$false
 foreach($choice in $choices){$pattern=$null;if($choice.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$pattern)){$pattern.Select();$selected=$true;break}}
 Assert $selected "No selectable option $option"
 Start-Sleep -Milliseconds 180
 $selection=(Find $comboName 'ComboBox').GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
 Assert ($selection.Current.Name -contains $option) "Selection did not change to $option"
}
function GetPicker {
 $condition=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$app.Id)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Window)))
 return [System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition) | Where-Object {$_.Current.Name -like 'Select a presentation*'} | Select-Object -First 1
}
function PickerControl($picker,[string]$controlName,[string]$controlType) {
 return $picker.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$controlName)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::$controlType)))))
}
$existingPicker=GetPicker
if($existingPicker){$existingPicker.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close();Start-Sleep -Milliseconds 300}
Check 'F01' 'All filter options selected using native selection peers' {Click 'AV Operator';Tab 'Presentations';foreach($option in @('All','Missing','UploadedNotVerified','VerifiedFiles','Failures')){SelectChoice 'Presentation status filter' $option};Snapshot 'verified-filters';'All five selected; results empty because unavailable.'}
Check 'F02' 'All route options selected with dispatch disabled' {Tab 'Upload and transfer';foreach($option in @('Auto','Cloud','DirectLan')){SelectChoice 'Transfer method' $option;Assert (-not(Find 'Start upload / transfer').Current.IsEnabled) 'Dispatch enabled'};Snapshot 'verified-routes';'All three selected; no transfer.'}
Check 'F03' 'Cancel native file picker with its actual Cancel button' {
 Click 'Select local file';Start-Sleep -Milliseconds 350;$picker=GetPicker;Assert ($null-ne$picker) 'No native picker';$cancel=PickerControl $picker 'Cancel' 'Button';Assert ($null-ne$cancel) 'No Cancel';$cancel.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 300;Assert ($null-eq(GetPicker)) 'Picker still open';'Cancellation verified against owned dialog.' }
Check 'F04' 'Select existing QA text fixture without enabling transfer' {
 Click 'Select local file';Start-Sleep -Milliseconds 350;$picker=GetPicker;Assert ($null-ne$picker) 'No picker';$edits=@($picker.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Edit))))
 $edits | ForEach-Object {[pscustomobject]@{name=$_.Current.Name;id=$_.Current.AutomationId}} | ConvertTo-Json | Set-Content (Join-Path $PSScriptRoot 'picker-controls.json')
 $fileEdit=$edits | Where-Object {$_.Current.AutomationId -eq '1148' -or $_.Current.Name -eq 'File name:'} | Select-Object -First 1
 Assert ($null-ne$fileEdit) 'No filename edit';$fixture=Join-Path $PSScriptRoot 'picker-fixture.txt';$fileEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($fixture)
 $open=PickerControl $picker 'Open' 'Button';$open.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 300
 Assert ($null-eq(GetPicker)) 'Picker still open';Assert ((Texts)-contains $fixture) 'Selected path not displayed';Assert (-not(Find 'Start upload / transfer').Current.IsEnabled) 'Dispatch enabled';Snapshot 'verified-file-selected';'Unsupported presentation extension is selectable; picker only, not promised validation.' }
Check 'F05' 'Selecting a missing QA path is rejected by the native picker' {
 Click 'Select local file';Start-Sleep -Milliseconds 350;$picker=GetPicker;$fileEdit=PickerControl $picker 'File name:' 'Edit';Assert ($null-ne$fileEdit) 'No filename edit'
 $fileEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue((Join-Path $PSScriptRoot 'does-not-exist-qa.pptx'))
 (PickerControl $picker 'Open' 'Button').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 350
 $qaWindows=@([System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$app.Id))))
 $qaWindows | ForEach-Object {[pscustomobject]@{name=$_.Current.Name;class=$_.Current.ClassName;text=@($_.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text)))|ForEach-Object{$_.Current.Name})}} | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $PSScriptRoot 'missing-file-dialog.json')
 $ok=$null;foreach($qaWindow in $qaWindows){$ok=PickerControl $qaWindow 'OK' 'Button';if($null-ne$ok){break}};Assert ($null-ne$ok) 'Missing file warning not found';$ok.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 200
 $picker=GetPicker;(PickerControl $picker 'Cancel' 'Button').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 200;Assert ((Texts)-contains (Join-Path $PSScriptRoot 'picker-fixture.txt')) 'Prior selection lost';'Native missing-file warning; previous selection retained.' }
Check 'F06' 'File selection survives navigation but no history created' {Click 'Events';Click 'AV Operator';Tab 'Upload and transfer';Assert ((Texts)-contains (Join-Path $PSScriptRoot 'picker-fixture.txt')) 'Path not retained in memory';Snapshot 'verified-file-return';'In-memory selected path retained.'}
Check 'T01' 'Timer controls with settled rebuilds' {Click 'Overview';Snapshot 'verified-timer-before';Click 'Extend timer by one minute';Click 'Shorten timer by one minute';Click 'Pause timer';Snapshot 'verified-timer-toggle';$first=(Texts)-contains 'Paused';Click 'Pause timer';$second=(Texts)-contains 'Paused';Assert ($first-ne$second) 'Pause did not toggle';Click 'Stop live timer';Assert ((Texts)-contains 'Paused') 'Stop did not pause';'Plus/minus and pause/resume/stop are local demo effects.'}
Check 'W01' 'Native narrow resize capture without foreground contamination' {Click 'AV Operator';Tab 'Upload and transfer';$scale=[AuditWindow]::GetDpiForWindow($app.MainWindowHandle)/96.0;$null=[AuditWindow]::MoveWindow($app.MainWindowHandle,30,30,[int](496*$scale),[int](539*$scale),$true);Start-Sleep -Milliseconds 300;Snapshot 'verified-narrow';$null=[AuditWindow]::MoveWindow($app.MainWindowHandle,30,30,[int](1376*$scale),[int](859*$scale),$true);Start-Sleep -Milliseconds 300;Snapshot 'verified-restored';'Actual client dimensions recorded per capture.'}
Click 'Overview'
Snapshot 'verified-overview-final'
$results | Format-Table -AutoSize
