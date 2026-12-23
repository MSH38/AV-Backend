param([Parameter(Mandatory)][int]$ProcessId,[switch]$CaptureOnly,[switch]$TextRendering,
    [ValidateSet('agenda-text','agenda-text-before')][string]$TextCapturePrefix='agenda-text',
    [switch]$KeyboardProbe,[switch]$TalkWorkflows,[switch]$VerifyTalkRestart,
    [switch]$InsertionWorkflow,[switch]$VerifyInsertionRestart)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class AgendaModalCapture {
 [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; }
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h,out Rect r);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out Rect r);
 [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int height,bool redraw);
 [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
 [DllImport("user32.dll")] private static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] private static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr extra);
 public static void Click(int x,int y) {
   if(!SetCursorPos(x,y)) throw new Exception("Cannot position the cursor");
   mouse_event(2,0,0,0,UIntPtr.Zero);
   mouse_event(4,0,0,0,UIntPtr.Zero);
 }
 [DllImport("user32.dll")] private static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
 public static void Key(byte key,bool control) {
   if(control) keybd_event(0x11,0,0,UIntPtr.Zero);
   keybd_event(key,0,0,UIntPtr.Zero);
   keybd_event(key,0,2,UIntPtr.Zero);
   if(control) keybd_event(0x11,0,2,UIntPtr.Zero);
 }
 public static void Resize(IntPtr h,int w,int height) {
   Rect c,r; GetClientRect(h,out c); GetWindowRect(h,out r);
   MoveWindow(h,0,0,w+r.Right-r.Left-c.Right,height+r.Bottom-r.Top-c.Bottom,true);
 }
 public static void Capture(IntPtr h,string path,int w,int height) {
   Rect r; GetClientRect(h,out r);
   if(r.Right!=w || r.Bottom!=height) throw new Exception(String.Format("Requested {0}x{1}; actual client {2}x{3}",w,height,r.Right,r.Bottom));
   using(var bitmap=new Bitmap(w,height)) using(var graphics=Graphics.FromImage(bitmap)) {
     var dc=graphics.GetHdc();
     try { if(!PrintWindow(h,dc,3)) throw new Exception("PrintWindow failed"); }
     finally { graphics.ReleaseHdc(dc); }
     if(bitmap.GetPixel(w/8,height/8).ToArgb()==bitmap.GetPixel(w/2,height/2).ToArgb() &&
        bitmap.GetPixel(w/2,height/2).ToArgb()==bitmap.GetPixel(w*7/8,height*7/8).ToArgb())
       throw new Exception("Capture appears blank");
     bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);
   }
 }
}
'@
$handle = (Get-Process -Id $ProcessId).MainWindowHandle
function Find-Control($name, $type) {
    $root = [Windows.Automation.AutomationElement]::FromHandle($handle)
    $condition = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty,$name)
    $root.FindAll([Windows.Automation.TreeScope]::Descendants,$condition) |
        Where-Object { $_.Current.ControlType -eq $type } | Select-Object -First 1
}
function Invoke-Button($name) {
    $button = Find-Control $name ([Windows.Automation.ControlType]::Button)
    if (!$button -or !$button.Current.IsEnabled) { throw "Button unavailable: $name" }
    $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 350
}
function Set-Field($name,$value) {
    $field = Find-Control $name ([Windows.Automation.ControlType]::Edit)
    $pattern = $field.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    $pattern.SetValue($value)
    if ($pattern.Current.Value -cne $value) { throw "Value mismatch: $name" }
}
function Assert-Text($name) {
    if (!(Find-Control $name ([Windows.Automation.ControlType]::Text))) { throw "Missing text: $name" }
}
function Assert-Picker($name,$label) {
    $picker = Find-Control $name ([Windows.Automation.ControlType]::ComboBox)
    $selection = $picker.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
    if ($selection.Count -ne 1 -or $selection[0].Current.Name -ne $label) { throw "Unexpected selection in $name" }
    $dropdown = $picker.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)
    $dropdown.Expand()
    try {
        Start-Sleep -Milliseconds 200
        $item = Find-Control $label ([Windows.Automation.ControlType]::ListItem)
        if (!$item -or $item.Current.IsOffscreen) { throw "Expanded item not visible: $label" }
    } finally { $dropdown.Collapse() }
}
function Capture($mode,$size) {
    foreach ($name in 'Cancel','Save locally only','Save & Sync Online') {
        $button = Find-Control $name ([Windows.Automation.ControlType]::Button)
        if (!$button -or $button.Current.IsOffscreen) { throw "Footer action not visible: $name" }
    }
    try {
        [AgendaModalCapture]::Capture($handle,(Join-Path $PSScriptRoot ("agenda-modal-$mode-{0}x{1}.png" -f $size[0],$size[1])),$size[0],$size[1])
    } catch { Write-Warning $_.Exception.Message }
}
if (Find-Control 'Add speaker to agenda' ([Windows.Automation.ControlType]::Text)) { Invoke-Button 'Cancel' }
Invoke-Button 'Agenda'
Start-Sleep -Seconds 2
if ($VerifyTalkRestart) {
    Assert-Text 'UIA local talk'
    Assert-Text 'UIA online talk'
    Assert-Text 'Omar El-Sayed, UIA assigned speaker, Sarah Mitchell'
    Invoke-Button 'Add speaker'
    'Restart restored both talks and all three assignments; Add Speaker is open.'
    return
}
if ($VerifyInsertionRestart) {
    Assert-Text 'UIA inserted talk'
    Assert-Text '10:25'
    Assert-Text 'Review 4 changes'
    Invoke-Button 'Add speaker'
    'Restart restored the inserted talk and shifted times; New Talk remains open.'
    return
}
if ($TalkWorkflows -or $InsertionWorkflow) {
    if ([string]::IsNullOrWhiteSpace($env:TECHNITE_DEMO_AGENDA_DB)) { throw 'Use a disposable Demo database for save verification' }
    [AgendaModalCapture]::Resize($handle, 1440, 900)
    Start-Sleep -Milliseconds 400
    function Choose-Mode($name) {
        $mode = Find-Control $name ([Windows.Automation.ControlType]::RadioButton)
        $mode.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    }
    function Choose-Item($pickerName,$label) {
        $picker = Find-Control $pickerName ([Windows.Automation.ControlType]::ComboBox)
        $popup = $picker.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)
        $popup.Expand()
        try {
            Start-Sleep -Milliseconds 200
            $item = Find-Control $label ([Windows.Automation.ControlType]::ListItem)
            if (!$item) { throw "Missing dropdown item: $label" }
            $selection = $null
            if ($item.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)) {
                $selection.Select()
            } else {
                [uint32]$foregroundProcess = 0
                $null = [AgendaModalCapture]::GetWindowThreadProcessId([AgendaModalCapture]::GetForegroundWindow(),[ref]$foregroundProcess)
                if ($foregroundProcess -ne $ProcessId) { throw 'Cannot select a popup item unless the Demo is in the foreground' }
                $point = $item.GetClickablePoint()
                [AgendaModalCapture]::Click([int]$point.X,[int]$point.Y)
                Start-Sleep -Milliseconds 200
            }
        } finally { $popup.Collapse() }
    }
    function Save-Workflow($button) {
        Invoke-Button $button
        if (Find-Control 'Add speaker to agenda' ([Windows.Automation.ControlType]::Text)) {
            $root = [Windows.Automation.AutomationElement]::FromHandle($handle)
            $condition = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text)
            $texts = $root.FindAll([Windows.Automation.TreeScope]::Descendants,$condition) | ForEach-Object { $_.Current.Name }
            throw "Save was rejected: $($texts | Select-Object -Last 16)"
        }
    }
    function New-Person($name) {
        Set-Field 'Speaker full name' $name
        Set-Field 'Professional title' 'Research engineer'
    }
    function Select-Sarah {
        Choose-Mode 'Existing speaker'
        Set-Field 'Search existing speakers' 'Sarah'
        Choose-Item 'Existing speaker' 'Sarah Mitchell'
    }
    function Select-ExistingTalk {
        Choose-Mode 'Existing talk'
        $label = '10:45{0}11:05 {1} AI in Action: From Strategy to Impact' -f [char]0x2013,[char]0x00B7
        Choose-Item 'Select existing talk' $label
        $field = Find-Control 'Start time' ([Windows.Automation.ControlType]::Edit)
        $value = $field.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current
        if (!$value.IsReadOnly -or $value.Value -ne '10:45') { throw 'Existing talk start is not read-only or changed' }
    }
    function Capture-Talk($mode) {
        (Find-Control 'Start time' ([Windows.Automation.ControlType]::Edit)).SetFocus()
        Start-Sleep -Milliseconds 300
        Capture $mode @(1440,900)
    }
    if ($InsertionWorkflow) {
        function Prepare-Insertion {
            Invoke-Button 'Add speaker'
            New-Person 'UIA insertion speaker'
            Set-Field 'Presentation title' 'UIA inserted talk'
            $position = 'After 10:00{0}10:20 {1} The Future of Digital Transformation in Egypt {1} Dr. Ahmed Hassan' -f [char]0x2013,[char]0x00B7
            Choose-Item 'Insert talk' $position
            Set-Field 'Talk duration (minutes)' '5'
            Assert-Text 'The talk does not fit in this gap. Choose another position, duration, or scheduling mode.'
            Choose-Item 'Scheduling mode' 'Shift following talks'
            Assert-Text ('Current 10:20{0}10:45 {1} Proposed 10:25{0}10:50 {2} 25 min' -f [char]0x2013,[char]0x2192,[char]0x00B7)
        }
        Prepare-Insertion
        Invoke-Button 'Cancel'
        Assert-Text 'Review 0 changes'
        Prepare-Insertion
        Capture-Talk 'insertion-selector'
        Invoke-Button 'Save & Sync Online'
        Assert-Text 'Confirm the proposed changes to following talks before saving.'
        $confirm = Find-Control 'I confirm the proposed shifts to following talks.' ([Windows.Automation.ControlType]::CheckBox)
        $confirm.SetFocus()
        Start-Sleep -Milliseconds 400
        Capture 'insertion-shift-preview' @(1440,900)
        $confirm.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
        Save-Workflow 'Save & Sync Online'
        Assert-Text 'UIA inserted talk'
        Assert-Text '10:25'
        Assert-Text 'Review 4 changes'
        'Verified preview, cancellation, required shift confirmation, and native save.'
        return
    }

    Invoke-Button 'Add speaker'
    New-Person 'UIA assigned speaker'
    Select-ExistingTalk
    Choose-Item 'Hall' 'Hall B'
    Assert-Text 'No existing talks in this session. Select New talk to create one.'
    Choose-Item 'Hall' 'Grand Ballroom'
    Select-ExistingTalk
    Capture-Talk 'new-speaker-existing-talk'
    Save-Workflow 'Save locally only'

    Invoke-Button 'Add speaker'
    Select-Sarah
    Select-ExistingTalk
    Capture-Talk 'existing-speaker-existing-talk'
    Save-Workflow 'Save & Sync Online'
    Assert-Text 'Omar El-Sayed, UIA assigned speaker, Sarah Mitchell'

    Invoke-Button 'Add speaker'
    New-Person 'UIA local speaker'
    Set-Field 'Presentation title' 'UIA local talk'
    Set-Field 'Start time' '13:00'
    Set-Field 'End time' '13:20'
    Capture-Talk 'new-speaker-new-talk'
    Save-Workflow 'Save locally only'
    Assert-Text 'UIA local talk'

    Invoke-Button 'Add speaker'
    Select-Sarah
    Set-Field 'Presentation title' 'UIA online talk'
    Set-Field 'Start time' '13:20'
    Set-Field 'End time' '13:40'
    Capture-Talk 'existing-speaker-new-talk'
    Save-Workflow 'Save & Sync Online'
    Assert-Text 'UIA online talk'
    'All four native save workflows persisted and updated the Agenda.'
    return
}
if ($TextRendering) {
    [AgendaModalCapture]::Resize($handle, 1440, 900)
    Start-Sleep -Milliseconds 500
    $arabic = -join (0x0645,0x0631,0x062D,0x0628,0x0627 | ForEach-Object { [char]$_ })
    function Capture-Text($name, $focus) {
        $field = Find-Control $focus ([Windows.Automation.ControlType]::Edit)
        $field.SetFocus()
        Start-Sleep -Milliseconds 500
        try {
            [AgendaModalCapture]::Capture($handle,(Join-Path $PSScriptRoot "$TextCapturePrefix-$name.png"),1440,900)
        } catch { Write-Warning $_.Exception.Message }
    }
    function Populate-Schedule {
        Set-Field 'Start time' '13:05'
        Set-Field 'End time' '13:40'
        Assert-Text 'Duration: 35 minutes'
        Set-Field 'Notes' "Line 1: English / $arabic.`r`nLine 2: Room B, 42!"
        $eventField = Find-Control 'Event' ([Windows.Automation.ControlType]::Edit)
        $value = $eventField.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current
        if (!$value.IsReadOnly -or [string]::IsNullOrWhiteSpace($value.Value)) { throw 'Event field is not populated and read-only' }
    }
    Invoke-Button 'Edit agenda item EVT-2026-042-TALK-02'
    Populate-Schedule
    Set-Field 'Presentation title' "Edited sample: $arabic / ABC xyz (42)"
    Set-Field 'Search existing speakers' 'Sarah'
    Capture-Text 'edit' 'Search existing speakers'
    Invoke-Button 'Cancel'
    Invoke-Button 'Add speaker'
    $mode = Find-Control 'Existing speaker' ([Windows.Automation.ControlType]::RadioButton)
    $mode.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Set-Field 'Search existing speakers' "$arabic / Sarah 42"
    Capture-Text 'existing' 'Search existing speakers'
    $mode = Find-Control 'New speaker' ([Windows.Automation.ControlType]::RadioButton)
    $mode.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Set-Field 'Speaker full name' "Alexandra Noor El-Masry Henderson / $arabic"
    Set-Field 'Professional title' "Senior Research Fellow, Clinical Informatics & Education (2026)"
    Set-Field 'Presentation title' "Agenda Sample 42: Clear Text, $arabic!"
    Populate-Schedule
    if ($KeyboardProbe) {
        $title = Find-Control 'Presentation title' ([Windows.Automation.ControlType]::Edit)
        $title.SetFocus()
        if ([AgendaModalCapture]::GetForegroundWindow() -ne $handle) { throw 'Keyboard probe requires the Demo window in the foreground' }
        $pattern = $title.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
        $original = $pattern.Current.Value
        try {
            $keyboardSample = 'ABC xyz 42!'
            $pattern.SetValue($keyboardSample)
            foreach ($key in @(0x41,0x43,0x23,0x08,0x24,0x2E)) {
                if ([AgendaModalCapture]::GetForegroundWindow() -ne $handle) { throw 'Demo window lost foreground focus' }
                [AgendaModalCapture]::Key($key, ($key -eq 0x41 -or $key -eq 0x43))
                Start-Sleep -Milliseconds 100
            }
            $actual = $pattern.Current.Value
            if ($actual -cne 'BC xyz 42') { throw "Unexpected keyboard result: $actual" }
            [AgendaModalCapture]::Key(0x41, $true)
            [AgendaModalCapture]::Key(0x56, $true)
            Start-Sleep -Milliseconds 200
            if ($pattern.Current.Value -cne $keyboardSample) { throw 'Copy/paste did not restore selected text' }
        } finally { $pattern.SetValue($original) }
        'Verified keyboard selection, copy/paste, caret movement, Backspace and Delete.'
    }
    Capture-Text 'schedule' 'Notes'
    Capture-Text 'speaker' 'Speaker full name'
    'Populated Add and Edit fields; verified read-only Event and calculated duration. Unsaved sample stays open.'
    return
}
$sizes = if ($CaptureOnly) { @(@(1366,768),@(1440,900),@(1920,1050)) } else { @(@(1366,768),@(1440,900),@(1920,1080)) }
foreach ($size in $sizes) {
    [AgendaModalCapture]::Resize($handle,$size[0],$size[1])
    Start-Sleep -Milliseconds 600
    Invoke-Button 'Add speaker'
    Assert-Text 'Add speaker to agenda'
    Capture 'new' $size
    if (!$CaptureOnly -and $size[0] -eq 1366) {
        $dayLabel = 'Day 1 {0} 26 Nov' -f [char]0x2014
        $sessionLabel = 'Session 01 {0} Opening keynotes' -f [char]0x00B7
        Assert-Picker 'Day' $dayLabel
        Assert-Picker 'Hall' 'Grand Ballroom'
        Assert-Picker 'Session' $sessionLabel
    }
    if (!$CaptureOnly) {
        Invoke-Button 'Save locally only'
        Assert-Text ("Enter the speaker{0}s professional title." -f [char]0x2019)
        Set-Field 'Start time' '12:00'
        Set-Field 'End time' '12:35'
        Assert-Text 'Duration: 35 minutes'
        Set-Field 'Speaker full name' 'Agenda UIA conflict probe'
        Set-Field 'Professional title' 'Test speaker'
        Set-Field 'Presentation title' 'Conflict probe'
        Set-Field 'Start time' '10:00'
        Set-Field 'End time' '10:20'
        Invoke-Button 'Save locally only'
        Assert-Text 'Hall or speaker conflict with The Future of Digital Transformation in Egypt.'
    }
    $mode = Find-Control 'Existing speaker' ([Windows.Automation.ControlType]::RadioButton)
    $mode.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 250
    Capture 'existing' $size
    Set-Field 'Search existing speakers' 'Sarah'
    Invoke-Button 'Cancel'
    Invoke-Button 'Edit agenda item EVT-2026-042-TALK-02'
    Assert-Text 'Edit agenda item'
    Capture 'edit' $size
    Invoke-Button 'Cancel'
}
Invoke-Button 'Add speaker'
Assert-Text 'Add speaker to agenda'
'Modal UIA completed; Add Speaker remains open. Review any viewport capture warnings above.'
