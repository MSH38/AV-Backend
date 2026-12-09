$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'native-audit.ps1') -Phase Probe
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class PickerCommands {
 [DllImport("user32.dll")] public static extern IntPtr GetDlgItem(IntPtr h,int id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")] public static extern IntPtr SendText(IntPtr h,uint message,IntPtr w,string text);
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,uint message,IntPtr w,IntPtr l);
}
'@
function Picker {
 $condition=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$app.Id)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Window)))
 return [System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition) | Where-Object {$_.Current.Name -like 'Select a presentation*'} | Select-Object -First 1
}
function Command($dialog,[int]$command){Assert ($null-ne$dialog) 'No owned dialog';$handle=[IntPtr]$dialog.Current.NativeWindowHandle;Assert ([PickerCommands]::GetDlgItem($handle,$command)-ne[IntPtr]::Zero) 'No native button';$null=[PickerCommands]::PostMessage($handle,0x111,[IntPtr]$command,[IntPtr]::Zero);Start-Sleep -Milliseconds 350}
function SetFilename($dialog,[string]$filename){$control=[PickerCommands]::GetDlgItem([IntPtr]$dialog.Current.NativeWindowHandle,1148);Assert ($control-ne[IntPtr]::Zero) 'No filename control';$null=[PickerCommands]::SendText($control,0xC,[IntPtr]::Zero,$filename)}
$cleanupCondition=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$app.Id)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Window)))
$cleanupWindows=@([System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cleanupCondition))
foreach($dialog in $cleanupWindows){$h=[IntPtr]$dialog.Current.NativeWindowHandle;if($dialog.Current.Name-like'Select a presentation*' -and [PickerCommands]::GetDlgItem($h,1148)-eq[IntPtr]::Zero -and [PickerCommands]::GetDlgItem($h,1)-ne[IntPtr]::Zero){Command $dialog 1}}
foreach($dialog in $cleanupWindows){$h=[IntPtr]$dialog.Current.NativeWindowHandle;if($dialog.Current.Name-like'Select a presentation*' -and [PickerCommands]::GetDlgItem($h,1148)-ne[IntPtr]::Zero){Command $dialog 2}}
Check 'NFILE01' 'Cancel actual owned common dialog' {Click 'AV Operator';Tab 'Upload and transfer';Click 'Select local file';Start-Sleep -Milliseconds 300;Command (Picker) 2;Assert ($null-eq(Picker)) 'Dialog remains';'Cancellation confirmed via native IDCANCEL.'}
Check 'NFILE02' 'Select QA-only fixture' {Click 'Select local file';Start-Sleep -Milliseconds 300;$dialog=Picker;SetFilename $dialog (Join-Path $PSScriptRoot 'picker-fixture.txt');Command $dialog 1;Assert ($null-eq(Picker)) 'Dialog remains';Assert ((Texts)-contains(Join-Path $PSScriptRoot 'picker-fixture.txt')) 'Path absent';Assert (-not(Find 'Start upload / transfer').Current.IsEnabled) 'Dispatch enabled';Snapshot 'native-file-selected';'Existing text fixture selected; no transfer.'}
Check 'NFILE03' 'Reject non-existing QA file and retain selected path' {
 Click 'Select local file';Start-Sleep -Milliseconds 300;$dialog=Picker;SetFilename $dialog (Join-Path $PSScriptRoot 'does-not-exist-qa.pptx');Command $dialog 1
 Assert ($null-ne(Picker)) 'Missing path accepted'
 $windowCondition=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$app.Id)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Window)))
 $windows=@([System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants,$windowCondition))
 $windows | ForEach-Object {[pscustomobject]@{name=$_.Current.Name;handle=$_.Current.NativeWindowHandle;class=$_.Current.ClassName}} | ConvertTo-Json | Set-Content (Join-Path $PSScriptRoot 'native-missing-file-windows.json')
 foreach($warning in $windows){$warningHandle=[IntPtr]$warning.Current.NativeWindowHandle;if($warning.Current.Name -ne $app.MainWindowTitle -and [PickerCommands]::GetDlgItem($warningHandle,1148)-eq[IntPtr]::Zero -and [PickerCommands]::GetDlgItem($warningHandle,1)-ne[IntPtr]::Zero){Command $warning 1}}
 Command (Picker) 2;Assert ($null-eq(Picker)) 'Dialog remains';Assert ((Texts)-contains(Join-Path $PSScriptRoot 'picker-fixture.txt')) 'Prior path lost';'Missing file did not replace prior selection.' }
Check 'NFILE04' 'Selected file survives navigation only' {Click 'Events';Click 'AV Operator';Tab 'Upload and transfer';Assert ((Texts)-contains(Join-Path $PSScriptRoot 'picker-fixture.txt')) 'Path not retained';Snapshot 'native-file-return';'Path retained in memory; no history created.'}
Click 'Overview'
Snapshot 'native-final-overview'
$results | Format-Table -AutoSize
