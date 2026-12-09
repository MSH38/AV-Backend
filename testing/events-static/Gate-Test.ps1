$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$results=@()
foreach($case in @(@{build='EventsDefault';setting='Static'},@{build='EventsStatic';setting=$null})){
 $env:TECHNITE_EVENTS_PROVIDER=$case.setting
 $exe=Join-Path $repo "src/AVSystem.Desktop/bin/$($case.build)/AVSystem.Desktop.exe"
 $p=Start-Process $exe -WorkingDirectory (Split-Path $exe) -PassThru
 try {
  foreach($i in 1..60){Start-Sleep -Milliseconds 200;$p.Refresh();if($p.MainWindowHandle -ne [IntPtr]::Zero){break}}
  $root=[System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
  $condition=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,'Events')
  $b=$root.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition) | Where-Object {$_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button} | Select-Object -First 1
  $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 400
  $nodes=$root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)
  $text=($nodes | ForEach-Object {$_.Current.Name}) -join "`n"
  $passed=$text.Contains('Static Events test mode is disabled.') -and !($text.Contains('TEST-EVT-001'))
  $results+=@{build=$case.build;setting=$case.setting;pid=$p.Id;passed=$passed}
 } finally {[void]$p.CloseMainWindow()}
}
Remove-Item Env:TECHNITE_EVENTS_PROVIDER -ErrorAction SilentlyContinue
$results | ConvertTo-Json | Tee-Object "$PSScriptRoot/gate-results.json"
if(@($results | Where-Object {!$_.passed}).Count){exit 1}
