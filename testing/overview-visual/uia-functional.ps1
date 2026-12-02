$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$results=[System.Collections.Generic.List[object]]::new()
$process=Get-Process AVSystem.Desktop | Where-Object {$_.Path -eq 'D:\Workshop\AV-System\AV-Backend\src\AVSystem.Desktop\bin\Visual\AVSystem.Desktop.exe'} | Select-Object -First 1
$root=[System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
function Find-Element($scope,[string]$name,$type) {
    $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)
    return $scope.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition) | Where-Object {$_.Current.ControlType -eq $type} | Select-Object -First 1
}
function Invoke-Button([string]$name) {
    $element=Find-Element $root $name ([System.Windows.Automation.ControlType]::Button)
    if(!$element){throw "Missing button: $name"}
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 250
}
function Assert-Text([string]$name) {
    if(!(Find-Element $root $name ([System.Windows.Automation.ControlType]::Text))){throw "Missing text: $name"}
}
function Check([string]$name,[scriptblock]$body) {
    try { & $body; $results.Add([pscustomobject]@{test=$name;passed=$true;details='UI Automation assertion passed'}) }
    catch {$results.Add([pscustomobject]@{test=$name;passed=$false;details=$_.Exception.Message})}
}
Check 'Overview startup' {Assert-Text 'Control Room Overview'}
Check 'Events navigation and Overview return' {Invoke-Button 'Events'; Assert-Text 'Search and open an event from the AV System API.'; Invoke-Button 'Overview'; Assert-Text 'Control Room Overview'}
Check 'Sidebar collapses and expands' {Invoke-Button 'Collapse sidebar'; if(!(Find-Element $root 'Expand sidebar' ([System.Windows.Automation.ControlType]::Button))){throw 'Not collapsed'}; Invoke-Button 'Expand sidebar'}
Check 'Readiness shortcut and return' {Invoke-Button 'Readiness check'; Assert-Text 'The event readiness checklist will appear here.'; Invoke-Button 'Overview'}
Check 'Local network status UI toggles and restores' {Invoke-Button 'Online'; if(!(Find-Element $root 'Offline' ([System.Windows.Automation.ControlType]::Button))){throw 'Offline state missing'}; Invoke-Button 'Offline'}
Check 'Timer increment/decrement preserves initial value' {Invoke-Button 'Shorten timer by one minute'; Assert-Text '11:34'; Invoke-Button 'Extend timer by one minute'; Assert-Text '12:34'}
foreach($button in @('Help','Notifications','User profile')) {
    Check "$button opens and closes" {
        $existing=Find-Element $root 'Close' ([System.Windows.Automation.ControlType]::Button)
        if($existing){$existing.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 200}
        Invoke-Button $button
        $expectedTitle=switch($button){'Help'{'Technite operations help'}'Notifications'{'Notification center'}default{'Welcome, Mohamed Ali'}}
        $close=$null
        for($attempt=0;$attempt -lt 40;$attempt++) {
            $title=Find-Element $root $expectedTitle ([System.Windows.Automation.ControlType]::Text)
            $close=Find-Element $root 'Close' ([System.Windows.Automation.ControlType]::Button)
            if($title -and $close){break}
            Start-Sleep -Milliseconds 100
        }
        if(!$title){throw "Dialog title missing: $expectedTitle"}
        if(!$close){throw 'Close button missing'}
        $close.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Milliseconds 200
    }
}
$results | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath testing/overview-visual/functional-results.json -Encoding UTF8
$results | Format-Table -AutoSize
if($results.Where({!$_.passed}).Count){exit 1}
