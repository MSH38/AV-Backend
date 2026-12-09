$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class EventsCapture {
[StructLayout(LayoutKind.Sequential)] public struct RECT {public int L,T,R,B;}
[DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h,out RECT r);
[DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
[DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
}
'@
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../src/AVSystem.Desktop/bin/EventsRealityCheck/AVSystem.Desktop.exe'))
$app=Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -PassThru
foreach($i in 1..60){Start-Sleep -Milliseconds 200;$app.Refresh();if($app.MainWindowHandle -ne [IntPtr]::Zero){break}}
$root=[System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
function Click($name){
 $c=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,$name)
 $b=$root.FindAll([System.Windows.Automation.TreeScope]::Descendants,$c) | Where-Object {$_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button} | Select-Object -First 1
 if(!$b){throw "Missing button $name"}
 $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 450
}
function Snapshot($name){
 $nodes=@($root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $n=$_.Current;[pscustomobject]@{name=$n.Name;type=$n.ControlType.ProgrammaticName;enabled=$n.IsEnabled;offscreen=$n.IsOffscreen} })
 $nodes | ConvertTo-Json -Depth 4 | Set-Content "$PSScriptRoot/$name.json"
}
$results=[Collections.Generic.List[object]]::new()
Click 'Events';Snapshot 'events-initial'
foreach($name in @('Egypt Innovation Summit 2026','Notifications','Help','User profile','Operator profile','Online','Offline','Collapse sidebar','Expand sidebar')){
 try {Click $name;Snapshot ($name.Replace(' ','-'));if($name -in @('Notifications','Help','User profile','Operator profile')){Click 'Close'};$results.Add(@{control=$name;invoked=$true})}
 catch{$results.Add(@{control=$name;invoked=$false;error=$_.Exception.Message})}
}
Click 'Grand Ballroom';Start-Sleep -Milliseconds 200
$menu=[System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$app.Id)) | Where-Object {$_.Current.ControlType -eq [System.Windows.Automation.ControlType]::MenuItem -and $_.Current.Name -eq 'Hall B'} | Select-Object -First 1
if($menu){$menu.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 300}
Snapshot 'hall-b'
Click 'Overview';Click 'Events';Snapshot 'events-return'
$r=[EventsCapture+RECT]::new();[void][EventsCapture]::GetClientRect($app.MainWindowHandle,[ref]$r)
$bmp=[Drawing.Bitmap]::new($r.R,$r.B);$g=[Drawing.Graphics]::FromImage($bmp)
try{$dc=$g.GetHdc();try{$ok=[EventsCapture]::PrintWindow($app.MainWindowHandle,$dc,3)}finally{$g.ReleaseHdc($dc)};if(!$ok){throw 'Capture failed'};$bmp.Save("$PSScriptRoot/events.png")}finally{$g.Dispose();$bmp.Dispose()}
[pscustomobject]@{utc=[DateTime]::UtcNow;pid=$app.Id;executable=$app.Path;started=$app.StartTime;dpi=[EventsCapture]::GetDpiForWindow($app.MainWindowHandle);width=$r.R;height=$r.B;commit=(git rev-parse HEAD);assemblies=@($app.Modules | Where-Object ModuleName -like 'AVSystem.*' | ForEach-Object { @{path=$_.FileName;sha256=(Get-FileHash $_.FileName).Hash;buildUtc=(Get-Item $_.FileName).LastWriteTimeUtc} });interactions=$results} | ConvertTo-Json -Depth 7 | Tee-Object "$PSScriptRoot/runtime.json"
