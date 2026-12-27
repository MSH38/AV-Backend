param([Parameter(Mandatory)][int]$ProcessId, [Parameter(Mandatory)][string]$FixtureRoot)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$manifest = Get-Content -Raw (Join-Path $FixtureRoot 'manifest.json') | ConvertFrom-Json
$process = Get-Process -Id $ProcessId
$handle = $process.MainWindowHandle
if ($handle -eq 0) { throw 'Native acceptance window unavailable' }
$checks = [Collections.Generic.List[string]]::new()
function Root { [Windows.Automation.AutomationElement]::FromHandle($handle) }
function Find($value, [switch]$Id) {
    $property = if ($Id) { [Windows.Automation.AutomationElement]::AutomationIdProperty } else { [Windows.Automation.AutomationElement]::NameProperty }
    $condition = [Windows.Automation.PropertyCondition]::new($property,$value)
    (Root).FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
}
function Wait-Ui($value,[switch]$Id) {
    for ($attempt=0; $attempt -lt 100; $attempt++) {
        $item = Find $value -Id:$Id
        if ($item) { return $item }
        Start-Sleep -Milliseconds 100
    }
    throw "Native control missing: $value"
}
function Invoke-Ui($value,[switch]$Id) {
    $item = Wait-Ui $value -Id:$Id
    if (!$item.Current.IsEnabled) { throw "Native control disabled: $value" }
    $item.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 500
}
function Assert-Selected($id) {
    $item = Wait-Ui $id -Id
    if ($item.Current.ItemStatus -ne 'Selected') { throw "Wrong target selection: $id" }
    $checks.Add("Exact stable selection: $id")
}
function Select-Filter($name,$prefix) {
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ComboBox)
    $combo = (Root).FindAll([Windows.Automation.TreeScope]::Descendants,$condition) | Where-Object {$_.Current.Name -eq $name} | Select-Object -First 1
    if (!$combo) { throw "ComboBox missing: $name" }
    $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 250
    $itemsCondition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ListItem)
    $items = $combo.FindAll([Windows.Automation.TreeScope]::Descendants,$itemsCondition)
    $option = $items | Where-Object {$_.Current.Name.StartsWith($prefix)} | Select-Object -First 1
    if (!$option) { throw "Filter option missing: $name / $prefix" }
    $option.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
    Start-Sleep -Milliseconds 400
}
function Open-Speaker {
    Invoke-Ui 'Speakers'
    $id = 'Speaker:' + $manifest.SpeakerId
    $null = Wait-Ui $id -Id
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id)
    $items = (Root).FindAll([Windows.Automation.TreeScope]::Descendants,$condition)
    if ($items.Count -ne 1) { throw 'Speaker directory duplicated stable ID' }
    Invoke-Ui $id -Id
}
$targets = @($manifest.Talks[0], ($manifest.Talks | Where-Object SessionId -ne $manifest.Talks[0].SessionId | Select-Object -First 1))
Open-Speaker
foreach ($talk in $targets) { $null = Wait-Ui ('SpeakerTalk:' + $talk.TalkId) -Id }
$checks.Add('One stable speaker entry; details include talks in different sessions/days')
foreach ($talk in $targets) {
    Invoke-Ui ('SpeakerTalk:' + $talk.TalkId) -Id
    Invoke-Ui 'Edit agenda'
    Assert-Selected ('AgendaTalk:' + $talk.TalkId)
    Open-Speaker
    Invoke-Ui ('SpeakerTalk:' + $talk.TalkId) -Id
    Invoke-Ui 'Open presentations'
    Assert-Selected ('PresentationTalk:' + $talk.TalkId + ':' + $talk.PresentationId)
    Invoke-Ui ('History:' + $talk.TalkId + ':' + $talk.PresentationId) -Id
    $context = Wait-Ui ('HistoryContext:' + $talk.TalkId + ':' + $talk.PresentationId) -Id
    if ([string]::IsNullOrWhiteSpace($context.Current.ItemStatus)) { throw 'Expected fixture versions missing' }
    $checks.Add('Version history identity: ' + $talk.TalkId + ' / ' + $talk.PresentationId + ' / ' + $context.Current.ItemStatus)
    Invoke-Ui 'Close'
    Invoke-Ui 'Upload presentation'
    $comboCondition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ComboBox)
    $choice = (Root).FindAll([Windows.Automation.TreeScope]::Descendants,$comboCondition) | Where-Object {$_.Current.Name -eq 'Speaker and talk'} | Select-Object -First 1
    if (!$choice) { throw 'Upload talk ComboBox unavailable' }
    if ($choice.Current.ItemStatus -ne ('Selected talk ' + $talk.TalkId)) { throw 'Upload stable Talk ID not preselected' }
    $checks.Add('Explicit Upload preselected stable Talk ID: ' + $talk.TalkId)
    Invoke-Ui 'Close'
    Open-Speaker
}
Invoke-Ui 'Back to speakers'
$editCondition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Edit)
$search = (Root).FindFirst([Windows.Automation.TreeScope]::Descendants,$editCondition)
if (!$search) { throw 'Speaker search input missing' }
$search.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('No such fictional person')
$null = Wait-Ui 'No results found'
$search.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('')
$null = Wait-Ui ('Speaker:' + $manifest.SpeakerId) -Id
$checks.Add('Native search excludes and restores stable speaker')
foreach ($name in @('Day filter','Hall filter','Session filter')) { $null = Wait-Ui $name }
$checks.Add('Authorized filter controls preserved')
Select-Filter 'Day filter' 'Day 2'
Select-Filter 'Hall filter' 'Hall B'
Select-Filter 'Session filter' 'Imaging Research'
$null = Wait-Ui ('Speaker:' + $manifest.SpeakerId) -Id
$checks.Add('Combined Day 2 / Hall B / Imaging Research filters preserve the recurring stable speaker')
Select-Filter 'Session filter' 'All sessions'
Select-Filter 'Hall filter' 'All halls'
Select-Filter 'Day filter' 'All days'
$checks | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $FixtureRoot 'native-results.json')
$process.CloseMainWindow() | Out-Null
if (!$process.WaitForExit(10000)) { throw 'Acceptance window did not close gracefully' }
$invariance = Get-Content -Raw (Join-Path $FixtureRoot 'navigation-invariance.json') | ConvertFrom-Json
if (!$invariance.Unchanged) { throw 'Navigation changed SQLite identity/schedule/default/review state or presentation files' }
$checks.Add('SQLite schedule, presentation identity, versions, reviews, defaults and file hashes unchanged')
$checks | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $FixtureRoot 'native-results.json')
$checks
