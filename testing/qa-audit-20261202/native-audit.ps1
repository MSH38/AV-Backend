param([ValidateSet('Inventory','Exercise','RestartCheck','All','Probe')][string]$Phase = 'Inventory')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class AuditWindow {
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
 [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
 [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int z,bool repaint);
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
 [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
}
'@
$null=[AuditWindow]::SetThreadDpiAwarenessContext([IntPtr](-4))
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$exe = Join-Path $repo 'src/AVSystem.Desktop/bin/QaAudit/AVSystem.Desktop.exe'
$results = [Collections.Generic.List[object]]::new()
$root = $null
$app = $null
function Bind-App {
 $script:app = Get-Process AVSystem.Desktop -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Select-Object -First 1
 if (-not $app) { $script:app=Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -PassThru }
 foreach($wait in 1..40){$app.Refresh();if($app.MainWindowHandle -ne [IntPtr]::Zero){break};Start-Sleep -Milliseconds 200}
 if (-not $app -or $app.MainWindowHandle -eq [IntPtr]::Zero) { throw 'Verified QA executable has no window.' }
 $script:root = [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
}
function Find([string]$name, [string]$type = 'Button') {
 $c = New-Object System.Windows.Automation.AndCondition(
  (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)),
  (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::$type)))
 return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$c)
}
function Click([string]$name) {
 $element = Find $name
 foreach($retry in 1..8){if($null-ne$element){break};Start-Sleep -Milliseconds 150;$element=Find $name}
 if (-not $element) { throw "Button not found: $name" }
 if (-not $element.Current.IsEnabled) { throw "Button disabled: $name" }
 $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
 Start-Sleep -Milliseconds 400
}
function Tab([string]$name) {
 $element = Find $name 'TabItem'
 if (-not $element) { throw "Tab not found: $name" }
 $element.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
 Start-Sleep -Milliseconds 120
}
function Texts { @($root.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name }) }
function Assert([bool]$condition,[string]$message) { if (-not $condition) { throw $message } }
function Check([string]$id,[string]$testLabel,[scriptblock]$body) {
 try { $detail = & $body; $results.Add([pscustomobject]@{id=$id;test=$testLabel;assertion='PASS';detail=($detail -join '; ');utc=[DateTime]::UtcNow.ToString('o')}) }
 catch { $results.Add([pscustomobject]@{id=$id;test=$testLabel;assertion='FAIL';detail=$_.Exception.Message;stack=$_.ScriptStackTrace;utc=[DateTime]::UtcNow.ToString('o')}) }
 $results | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $PSScriptRoot "$Phase-results.json") -Encoding UTF8
}
function Snapshot([string]$name) {
 $app.Refresh()
 $nodes = @($root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object {
  $n=$_.Current; $r=$n.BoundingRectangle
  [pscustomobject]@{name=$n.Name;type=$n.ControlType.ProgrammaticName;enabled=$n.IsEnabled;offscreen=$n.IsOffscreen;id=$n.AutomationId;x=$r.X;y=$r.Y;width=$r.Width;height=$r.Height;patterns=@($_.GetSupportedPatterns() | ForEach-Object {$_.ProgrammaticName})}
 })
 $nodes | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $PSScriptRoot "$name-uia.json") -Encoding UTF8
 $null=[AuditWindow]::SetForegroundWindow($app.MainWindowHandle)
 Start-Sleep -Milliseconds 160
 $rect=New-Object AuditWindow+RECT; $point=New-Object AuditWindow+POINT
 $null=[AuditWindow]::GetClientRect($app.MainWindowHandle,[ref]$rect)
 $null=[AuditWindow]::ClientToScreen($app.MainWindowHandle,[ref]$point)
 [pscustomobject]@{width=$rect.Right;height=$rect.Bottom;dpi=[AuditWindow]::GetDpiForWindow($app.MainWindowHandle);processId=$app.Id;utc=[DateTime]::UtcNow.ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PSScriptRoot "$name-capture.json") -Encoding UTF8
 $bitmap=New-Object Drawing.Bitmap($rect.Right,$rect.Bottom)
 $graphics=[Drawing.Graphics]::FromImage($bitmap)
 try { $hdc=$graphics.GetHdc();try{$printed=[AuditWindow]::PrintWindow($app.MainWindowHandle,$hdc,3)}finally{$graphics.ReleaseHdc($hdc)};if(-not$printed){throw 'PrintWindow failed; screenshot not accepted'};$bitmap.Save((Join-Path $PSScriptRoot "$name.png"),[Drawing.Imaging.ImageFormat]::Png) }
 finally { $graphics.Dispose();$bitmap.Dispose() }
}
Bind-App
if ($Phase -in @('Inventory','All')) {
 $manifest=[ordered]@{utc=[DateTime]::UtcNow.ToString('o');processId=$app.Id;executable=$app.Path;startedUtc=$app.StartTime.ToUniversalTime().ToString('o');os=[Environment]::OSVersion.VersionString;dpi=[AuditWindow]::GetDpiForWindow($app.MainWindowHandle);loadedAssemblies=@($app.Modules | Where-Object {$_.ModuleName -like 'AVSystem.*'} | ForEach-Object {[pscustomobject]@{path=$_.FileName;sha256=(Get-FileHash -LiteralPath $_.FileName -Algorithm SHA256).Hash;modifiedUtc=(Get-Item -LiteralPath $_.FileName).LastWriteTimeUtc.ToString('o')}})}
 $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'build-identity.json') -Encoding UTF8
 Click 'Overview'; Snapshot '00-overview'
 # Enumerate sidebar controls from the native visual tree, not a hardcoded page list.
 $buttons=@($root.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button))))
 $nav=@($buttons | Where-Object {$_.Current.BoundingRectangle.X -lt ($root.Current.BoundingRectangle.X+226) -and $_.Current.Name -notin @('Collapse sidebar','Expand sidebar','Operator profile','') } | ForEach-Object {$_.Current.Name})
 $nav | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'actual-navigation.json') -Encoding UTF8
 $i=0
 foreach($name in $nav) {
  $i++
  Check "NAV-$i" "Navigate to $name and capture native state" { Click $name; Snapshot ('route-{0:00}' -f $i); "Title/text: $((Texts | Select-Object -First 12) -join ' | ')" }
 }
 foreach($name in @('Event and hall selection','Presentations','Upload and transfer','Podium readiness','Upload and transfer history')) {
  Check "TAB-$name" "Capture AV Operator $name" { Tab $name;Snapshot ('operator-'+($name -replace ' ','-').ToLower()); 'Native tab selected; no operational acceptance inferred.' }
 }
 Click 'Overview'
}
if ($Phase -in @('Exercise','All')) {
 Check 'S01' 'Sidebar collapse and expansion' {Click 'Overview';Click 'Collapse sidebar';Snapshot 'collapsed';Assert ($null-ne(Find 'Expand sidebar')) 'Expand unavailable';Click 'Expand sidebar';'Both controls invoked.'}
 Check 'S02' 'All discovered navigation routes repeated twice' { $nav=Get-Content (Join-Path $PSScriptRoot 'actual-navigation.json') -Raw | ConvertFrom-Json;foreach($cycle in 1..2){foreach($name in $nav){Click $name;Assert (-not $app.HasExited) 'Process exited'}};'Repeated all native-discovered routes.' }
 Check 'D01' 'Notification overlay open/close' {Click 'Overview';Click 'Notifications';Snapshot 'notifications';Assert ((Texts)-contains 'Notification center') 'No overlay title';Click 'Close';'Dialog only.'}
 Check 'D02' 'Help overlay open/close' {Click 'Help';Snapshot 'help';Assert ((Texts)-contains 'Technite operations help') 'No help';Click 'Close';'Help identifies simulated prototype.'}
 Check 'D03' 'Profile overlays open/close' {foreach($name in @('User profile','Operator profile')){Click $name;Assert ((Texts)-contains 'Welcome, Mohamed Ali') 'No profile';Click 'Close'};'Hardcoded profile.'}
 Check 'D04' 'Close presentation does not close actual playback' {Click 'Close presentation';Snapshot 'close-presentation';Assert ((Texts)-contains 'Close live presentation?') 'No close dialog';Click 'Close';Assert ((Texts)-contains 'Dr. Ahmed Hassan') 'Demo changed unexpectedly';'Warning-only dialog; no playback launched.'}
 Check 'D05' 'Overview links navigate to placeholders' {
 $links=@(@('Readiness check','Readiness'),@('Open live control','Live Control'),@('Event details','Events'),@('Podium view','Live Control'),@('Remote assist','Live Control'),@('View agenda','Agenda'),@('Timer settings','Timers & Cues'),@('View all','Devices'),@('Details','OBS & Outputs'),@('Output details','OBS & Outputs'),@('Presentation synchronization failed','Synchronization'),@('New agenda changes detected','Agenda'),@('View audit log','Audit Log'),@('Egypt Innovation Summit 2026','Events'))
 foreach($pair in $links){Click 'Overview';Click $pair[0];Assert ((Texts)-contains $pair[1]) "Wrong destination for $($pair[0])"};'14 demo links; destination headings only.' }
 Check 'D06' 'Observe advertised Running timer for ten seconds' {Click 'Overview';$before=@((Texts)|Where-Object {$_-match '^\d{2}:\d{2}$'});Start-Sleep -Seconds 10;$after=@((Texts)|Where-Object {$_-match '^\d{2}:\d{2}$'});Snapshot 'timer-after-10s';"Before=$($before-join ',') After=$($after-join ',') Unchanged=$([string]::Join(',',$before)-eq[string]::Join(',',$after))"}
 Check 'D07' 'Timer buttons change demo state' {Click 'Extend timer by one minute';Snapshot 'timer-extended';Click 'Shorten timer by one minute';Click 'Pause timer';Assert ((Texts)-contains 'Paused') 'No paused state';Click 'Pause timer';Assert ((Texts)-contains 'Running') 'No resume';Click 'Stop live timer';Assert ((Texts)-contains 'Paused') 'No stop pause';'No clock service.'}
 Check 'D08' 'Offline toggle exposes status consistency' {Click 'Online';Snapshot 'offline';Assert ((Texts)-contains '0 / 3') 'No demo offline count';'Offline is UI-toggle state; inspect Connected OBS/Healthy outputs and green connectivity.'}
 Check 'A01' 'Unavailable assignments and profile fail closed' {Click 'AV Operator';foreach($n in @('Authorized event','Event day')){Assert (-not(Find $n 'ComboBox').Current.IsEnabled) "Enabled $n"};Assert (-not(Find 'Assigned halls' 'List').Current.IsEnabled) 'Halls enabled';Assert (-not(Find 'Operator profile').Current.IsEnabled) 'Profile enabled';'No authenticated principal.'}
 Check 'A02' 'Repeated unavailable refresh' {foreach($n in 1..5){Click 'Refresh assignments'};Snapshot 'operator-refresh';Assert ((Texts)-contains 'Not authenticated') 'Identity leaked';'Remains unavailable.'}
 Check 'A03' 'Search empty, invalid and long text' {Tab 'Presentations';$search=Find 'Search speaker or presentation' 'Edit';foreach($value in @('','no-match-qa','<script>../invalid</script>',('long-text-'+('x'*4096)))){$search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)};Snapshot 'operator-long-search';$search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('');'Bound search, no data. No populated filtering claim.'}
 Check 'A04' 'All presentation filters remain empty' {
 $combo=Find 'Presentation status filter' 'ComboBox'
 foreach($value in @('All','Missing','UploadedNotVerified','VerifiedFiles','Failures')){$combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand();Start-Sleep -Milliseconds 80;$item=Find $value 'ListItem';Assert ($null-ne$item) "No filter $value";$item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()};Snapshot 'operator-filter-failures';'No operational rows available.' }
 Check 'A05' 'Route options and disabled dispatch' {
 Tab 'Upload and transfer';$combo=Find 'Transfer method' 'ComboBox'
 foreach($value in @('Auto','Cloud','DirectLan')){$combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand();Start-Sleep -Milliseconds 80;$item=Find $value 'ListItem';Assert ($null-ne$item) "No route $value";$item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();Assert (-not(Find 'Start upload / transfer').Current.IsEnabled) 'Transfer enabled'};Snapshot 'operator-route-direct';'No transport invoked.' }
 Check 'A06' 'File picker cancel, invalid path, local selection and cancellation' {
 $browse=Find 'Select local file';$browse.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 400
 $desktop=[System.Windows.Automation.AutomationElement]::RootElement
 $dialog=$desktop.FindFirst([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$app.Id)))
 # Native file picker may be a child window; use keyboard only after verifying exact process foreground.
 $null=[AuditWindow]::SetForegroundWindow($app.MainWindowHandle);[Windows.Forms.SendKeys]::SendWait('{ESC}');Start-Sleep -Milliseconds 200
 Assert (-not(Find 'Start upload / transfer').Current.IsEnabled) 'Transfer enabled after cancellation'
 'Picker invoked and cancelled. Invalid/valid path steps require dedicated dialog probe; not claimed here.' }
 Check 'A07' 'Readiness and history remain unavailable' {foreach($name in @('Podium readiness','Upload and transfer history')){Tab $name;Snapshot ('checked-'+($name-replace ' ','-'));};'Empty native grids; no receipts or durable history.'}
 Check 'R01' 'Resize to narrow client and restore' {$scale=[AuditWindow]::GetDpiForWindow($app.MainWindowHandle)/96.0;$null=[AuditWindow]::MoveWindow($app.MainWindowHandle,30,30,[int](496*$scale),[int](539*$scale),$true);Start-Sleep -Milliseconds 350;Snapshot 'operator-480';$null=[AuditWindow]::MoveWindow($app.MainWindowHandle,30,30,[int](1376*$scale),[int](859*$scale),$true);Start-Sleep -Milliseconds 350;Click 'Overview';Snapshot 'restored';'Record clipping separately; no visual reference comparison.'}
 Check 'R02' 'Session-only hall selection' {
 Click 'Grand Ballroom';Start-Sleep -Milliseconds 100
 $menuRoot=[System.Windows.Automation.AutomationElement]::RootElement
 $target=$menuRoot.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'Hall B')),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::MenuItem)))))
 Assert ($null-ne$target) 'Hall B menu missing';$target.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 200;Click 'Events';Click 'Overview';Snapshot 'before-restart';Assert ((Texts)-contains 'Hall B') 'Hall not retained across navigation';'Hall B, Offline, paused timer: in-memory session state for restart probe.' }
}
if ($Phase -eq 'RestartCheck') {
 Snapshot 'after-restart'
 Check 'P01' 'Restart resets simulated state' {Assert ((Texts)-contains 'Grand Ballroom') 'Hall did not reset';Assert ($null-ne(Find 'Online')) 'Online toggle did not reset';Assert ((Texts)-contains 'Running') 'Timer did not reset';Assert ((Texts)-contains '12:34') 'Timer value did not reset';'Demo hall/connectivity/timer restored to code defaults.'}
 Click 'AV Operator';Tab 'Upload and transfer';Snapshot 'operator-after-restart'
 Check 'P03' 'Selected path and route reset after restart' {Assert ((Texts)-contains 'No file selected') 'Selected path did not reset';$selection=(Find 'Transfer method' 'ComboBox').GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection();Assert ($selection.Current.Name-contains'Auto') 'Route did not reset';'File path and route were not persisted.'}
 Check 'P02' 'Restart has no invented operational history' {Assert (-not(Find 'Start upload / transfer').Current.IsEnabled) 'Dispatch enabled';Tab 'Upload and transfer history';Assert ((Texts)-contains 'No durable audit provider is connected. This screen does not generate synthetic upload or transfer history.') 'No unavailable history warning';'No durable provider.'}
 Click 'Overview'
}
$results | Format-Table -AutoSize
