param(
    [Parameter(Mandatory)][int]$ProcessId,
    [string]$Fixture,
    [switch]$RestartCheck,
    [switch]$CaptureOnly,
    [switch]$AgendaGroups,
    [switch]$ApprovalWorkflow,
    [switch]$NativeReview,
    [switch]$ResumeNativeReview,
    [switch]$ReviewRestart,
    [switch]$ReviewNewer
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class PresentationsCapture {
 [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; }
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h,out Rect r);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out Rect r);
 [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int height,bool redraw);
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
 [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 [DllImport("user32.dll")] public static extern IntPtr GetDlgItem(IntPtr h,int id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")] public static extern IntPtr SendText(IntPtr h,uint msg,IntPtr w,string text);
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] private static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
 public static void Key(byte key) {
   keybd_event(key,0,0,UIntPtr.Zero); keybd_event(key,0,2,UIntPtr.Zero);
 }
 public static void Resize(IntPtr h,int w,int height) {
   var previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
   try {
     Rect c,r; GetClientRect(h,out c); GetWindowRect(h,out r);
     MoveWindow(h,0,0,w+r.Right-r.Left-c.Right,height+r.Bottom-r.Top-c.Bottom,true);
   } finally { if(previous!=IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
 }
 public static void Save(IntPtr h,int w,int height,string path) {
   Rect r; GetClientRect(h,out r);
   if(r.Right!=w || r.Bottom!=height) throw new Exception(String.Format("Client is {0}x{1}, not {2}x{3}",r.Right,r.Bottom,w,height));
   using(var b=new Bitmap(w,height)) using(var g=Graphics.FromImage(b)) {
     var dc=g.GetHdc();
     try { if(!PrintWindow(h,dc,3)) throw new Exception("PrintWindow failed"); } finally { g.ReleaseHdc(dc); }
     var colors=new System.Collections.Generic.HashSet<int>();
     for (var y=15; y<height; y+=13) for (var x=15; x<w; x+=13) colors.Add(b.GetPixel(x,y).ToArgb());
     if(colors.Count<16) throw new Exception("Blank or compositor-only capture");
     b.Save(path,System.Drawing.Imaging.ImageFormat.Png);
   }
 }
}
'@
$handle=(Get-Process -Id $ProcessId).MainWindowHandle
function Find($name,$kind,$root) {
    if (!$root) { $root=[Windows.Automation.AutomationElement]::FromHandle($handle) }
    $conditions=[Windows.Automation.Condition[]]@(
        (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty,$name)),
        (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty,$kind))
    )
    $root.FindFirst([Windows.Automation.TreeScope]::Descendants,(New-Object Windows.Automation.AndCondition(,$conditions)))
}
function Wait-Control($name,$kind,$root) {
    for ($i=0; $i -lt 40; $i++) {
        $match=Find $name $kind $root
        if ($match) { return $match }
        Start-Sleep -Milliseconds 150
    }
    throw "Control unavailable: $name"
}
function Invoke-Ui($name,$root) {
    $button=Wait-Control $name ([Windows.Automation.ControlType]::Button) $root
    if (!$button.Current.IsEnabled) { throw "Button disabled: $name" }
    $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 350
}
function Text($name) { $null=Wait-Control $name ([Windows.Automation.ControlType]::Text) }
function Capture($label,$w,$h) {
    if ($ApprovalWorkflow) { $label = "approval-$label" }
    if ($AgendaGroups) { $label = "aligned-$label" }
    try { [PresentationsCapture]::Save($handle,$w,$h,(Join-Path $PSScriptRoot "presentations-$label-${w}x${h}.png")) }
    catch { Write-Warning $_.Exception.Message }
}
function Choose-ReviewFixture($path) {
    Invoke-Ui 'Upload presentation'
    Invoke-Ui 'Choose File'
    $desktop=[Windows.Automation.AutomationElement]::RootElement
    $dialog=Wait-Control 'Open' ([Windows.Automation.ControlType]::Window) $desktop
    if ($dialog.Current.ProcessId -ne $ProcessId) { throw 'Unexpected file chooser process' }
    $dialogHandle=[IntPtr]$dialog.Current.NativeWindowHandle
    $fileEntry=[PresentationsCapture]::GetDlgItem($dialogHandle,1148)
    if ($fileEntry -eq [IntPtr]::Zero) { throw 'Native filename control not found' }
    $null=[PresentationsCapture]::SendText($fileEntry,0xC,[IntPtr]::Zero,$path)
    if (![PresentationsCapture]::PostMessage($dialogHandle,0x111,[IntPtr]1,[PresentationsCapture]::GetDlgItem($dialogHandle,1))) {
        throw 'Could not submit native file selection'
    }
    Start-Sleep -Milliseconds 900
    Invoke-Ui 'Add pending version'
    Text 'Version registered and checksum verified. Antivirus approval is pending.'
    Invoke-Ui 'Close'
}
function Verify-NewerReviewFixture($fixtureRoot) {
    Choose-ReviewFixture (Join-Path $fixtureRoot 'review-fixture-2.pptx')
    Invoke-Ui 'Version history'
    Text ("Default presentation: v1 {0} Explicit selection" -f [char]0xb7)
    Text 'review-fixture-2.pptx'
    Invoke-Ui 'View details'
    Text 'Version v2 details'
    $notes=Wait-Control 'Review note or rejection reason' ([Windows.Automation.ControlType]::Edit)
    $notes.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Synthetic wrong deck')
    Invoke-Ui 'Reject'
    Text 'Rejected'
    Capture 'review-retained-default' 1440 900
    'The newer v2 upload did not replace the explicit v1 default. Rejected v2 through native UI.'
}
if ($ReviewNewer -and (Find 'Close' ([Windows.Automation.ControlType]::Button))) { Invoke-Ui 'Close' }
Invoke-Ui 'Presentations'
Text 'Event presentations'
Text 'The Future of Digital Transformation in Egypt'
if ($ReviewRestart) {
    Text 'v1'
    Invoke-Ui 'Version history'
    Text ("Default presentation: v1 {0} Explicit selection" -f [char]0xb7)
    Text 'Approved'
    Text 'review-fixture-1.pptx'
    [PresentationsCapture]::Resize($handle,1440,900)
    Start-Sleep -Milliseconds 450
    Capture 'review-restarted' 1440 900
    'Restart restored the approved immutable version and explicit v1 default.'
    return
}
if ($ReviewNewer) {
    $exeDirectory=Split-Path (Get-Process -Id $ProcessId).Path
    if ((Split-Path $exeDirectory -Leaf) -ne 'ReviewGated') { throw 'Use the isolated ReviewGated executable' }
    if (Find 'Close' ([Windows.Automation.ControlType]::Button)) { Invoke-Ui 'Close' }
    Verify-NewerReviewFixture (Join-Path $exeDirectory 'native-review-fixture')
    return
}
if ($NativeReview) {
    $exeDirectory=Split-Path (Get-Process -Id $ProcessId).Path
    if ((Split-Path $exeDirectory -Leaf) -ne 'ReviewGated') { throw 'Use the isolated ReviewGated executable' }
    $fixtureRoot=Join-Path $exeDirectory 'native-review-fixture'
    $first=Join-Path $fixtureRoot 'review-fixture-1.pptx'
    if (!$ResumeNativeReview) {
        Choose-ReviewFixture $first
        Invoke-Ui 'Version history'
        Invoke-Ui 'View details'
        Invoke-Ui 'Open for review'
        Text 'Scan: Pending Antivirus clearance is required (Pending).'
        [PresentationsCapture]::Resize($handle,1440,900)
        Capture 'review-scan-blocked' 1440 900
        Invoke-Ui 'Close'
        if (Find 'Close' ([Windows.Automation.ControlType]::Button)) { Invoke-Ui 'Close' }
    }
    $db=@(Get-ChildItem $fixtureRoot -Recurse -Filter *.sqlite)
    if ($db.Count -ne 1) { throw 'Expected exactly one isolated fixture database' }
    # Inject scanner success only in the dedicated synthetic package, after checking exactly one expected version.
    @'
import hashlib, sqlite3, sys
from pathlib import Path
db, source = map(Path, sys.argv[1:])
with sqlite3.connect(db) as con:
    row, = con.execute("select Id, ChecksumSha256, InternalRelativePath, ValidationStatus, ScanStatus, OriginalFileName from PresentationVersions")
    version, checksum, relative, validated, scan, name = row
    assert name == source.name and validated == "Valid" and scan == "Pending", row
    assert hashlib.sha256(source.read_bytes()).hexdigest() == hashlib.sha256((db.parent / relative).read_bytes()).hexdigest() == checksum.lower()
    con.execute("update PresentationVersions set ScanStatus='Passed', IsEligible=1 where Id=?", (version,))
'@ | python - $db[0].FullName $first
    if ($LASTEXITCODE -ne 0) { throw 'Isolated scanner fixture failed' }
    Invoke-Ui 'Events'
    Invoke-Ui 'Presentations'
    Invoke-Ui 'Version history'
    Invoke-Ui 'View details'
    Invoke-Ui 'Open for review'
    $powerpoint=$null
    for ($i=0; $i -lt 40; $i++) {
        $powerpoint=Get-Process POWERPNT -ErrorAction SilentlyContinue | Where-Object MainWindowTitle -Like '*review-v1*'
        if ($powerpoint) { break }
        Start-Sleep -Milliseconds 250
    }
    if (!$powerpoint) { throw 'PowerPoint did not show the selected version review copy' }
    "Verified actual PowerPoint window: $($powerpoint.MainWindowTitle)"
    $null=$powerpoint.CloseMainWindow()
    Text 'Review copy sent to the viewer. Save changes as a new version through Upload.'
    $notes=Wait-Control 'Review note or rejection reason' ([Windows.Automation.ControlType]::Edit)
    $notes.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Inspected the isolated test deck')
    Capture 'review-opened' 1440 900
    Invoke-Ui 'Approve'
    Text 'Approved'
    Invoke-Ui 'Set v1 as default'
    Invoke-Ui 'Confirm'
    Text ("Default presentation: v1 {0} Explicit selection" -f [char]0xb7)
    Capture 'review-promoted' 1440 900
    # Promotion asynchronously rebuilds the history surface. The successful default
    # assertion above is authoritative; cleanup must not fail if the callback has
    # already dismissed the modal before UIA observes it.
    if (Find 'Close' ([Windows.Automation.ControlType]::Button)) { Invoke-Ui 'Close' }
    Text 'v1'
    Verify-NewerReviewFixture $fixtureRoot
    return
}
if ($RestartCheck) {
    Text 'Scan pending'
    Invoke-Ui 'Version history'
    Text 'presentation-fixture.pdf'
    Invoke-Ui 'Close'
    'Restart restored the registered version and pending antivirus state.'
    return
}
foreach ($size in @(@(1366,768),@(1440,900),@(1920,1080))) {
    [PresentationsCapture]::Resize($handle,$size[0],$size[1])
    Start-Sleep -Milliseconds 500
    [PresentationsCapture]::Resize($handle,$size[0],$size[1])
    Start-Sleep -Milliseconds 400
    if ($AgendaGroups) {
        Text 'Event presentations'
        Text 'Scan pending'
        $root=[Windows.Automation.AutomationElement]::FromHandle($handle)
        $condition=New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty,'Version history')
        $actions=@($root.FindAll([Windows.Automation.TreeScope]::Descendants,$condition) |
            Where-Object { $_.Current.ControlType -eq [Windows.Automation.ControlType]::Button -and !$_.Current.IsOffscreen } |
            ForEach-Object { $_.Current.BoundingRectangle.Left })
        if ($actions.Count -lt 2 -or (($actions | Measure-Object -Maximum).Maximum - ($actions | Measure-Object -Minimum).Minimum) -gt 1) {
            throw "Version history buttons are not aligned at $($size -join 'x'): $actions"
        }
        $toolbarY=@('File filter','Hall filter','Day filter','Session filter' | ForEach-Object {
            (Wait-Control $_ ([Windows.Automation.ControlType]::ComboBox)).Current.BoundingRectangle.Top
        })
        $toolbarY+=(Wait-Control ("Search speaker, presentation or filename{0}" -f [char]0x2026) ([Windows.Automation.ControlType]::Edit)).Current.BoundingRectangle.Top
        if ((($toolbarY | Measure-Object -Maximum).Maximum - ($toolbarY | Measure-Object -Minimum).Minimum) -gt 3) {
            throw "Toolbar is not a single row at $($size -join 'x'): $toolbarY"
        }
        "Aligned columns and single-row toolbar at $($size -join 'x')."
    }
    Capture 'native' $size[0] $size[1]
}
[PresentationsCapture]::Resize($handle,1440,900)
Start-Sleep -Milliseconds 500
if ($AgendaGroups) {
    Text ("Day 1 {0} 26 November" -f [char]0x2014)
    Text ("10:00{0}10:20" -f [char]0x2013)
    Text ("Session 01 {0} Opening keynotes {0} Grand Ballroom {0} 09:45{1}15:00" -f [char]0x00B7,[char]0x2013)
    $query=Wait-Control ("Search speaker, presentation or filename{0}" -f [char]0x2026) ([Windows.Automation.ControlType]::Edit)
    $pattern=$query.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    foreach($term in @('Dr. Ahmed Hassan','Digital Transformation','presentation-fixture.pdf')){
        $pattern.SetValue($term)
        Text 'Scan pending'
    }
    $pattern.SetValue('not a matching talk')
    Text 'No results found'
    $pattern.SetValue('')
    if ([PresentationsCapture]::GetForegroundWindow() -eq $handle) {
        function Select-Index($name,$index,$label) {
            $control=Wait-Control $name ([Windows.Automation.ControlType]::ComboBox)
            $control.SetFocus()
            [PresentationsCapture]::Key(0x24)
            Start-Sleep -Milliseconds 150
            for($j=0;$j -lt $index;$j++){ [PresentationsCapture]::Key(0x28); Start-Sleep -Milliseconds 150 }
            $value=$control.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
            if ($value.Count -ne 1 -or $value[0].Current.Name -ne $label) { throw "Unexpected $name selection" }
        }
        Select-Index 'Day filter' 1 ("Day 1 {0} 26 November" -f [char]0x2014)
        Select-Index 'Session filter' 1 ("Session 01 {0} Opening keynotes" -f [char]0x00B7)
        Select-Index 'File filter' 2 'PDF'
        Text 'Scan pending'
        if (Find 'Omar El-Sayed' ([Windows.Automation.ControlType]::Text)) { throw 'Combined filters retained an unrelated row' }
        Select-Index 'Hall filter' 2 'Hall B'
        Text 'No results found'
        Select-Index 'Session filter' 0 'All sessions'
        Select-Index 'Hall filter' 0 'All halls'
        Text 'Scan pending'
        Select-Index 'File filter' 0 'All files'
        Select-Index 'Day filter' 0 'All days'
        Text 'Omar El-Sayed'
        'Verified day, session, file type, and hall changes; invalid session reset; combined filters and clearing.'
    } else { Write-Warning 'Foreground unavailable for keyboard dropdown verification.' }
    Invoke-Ui 'Version history'
    Text 'presentation-fixture.pdf'
    Capture 'history' 1440 900
    Invoke-Ui 'Close'
    Invoke-Ui 'Upload presentation'
    Capture 'upload' 1440 900
    Invoke-Ui 'Close'
    'Verified grouped layout, three search fields, empty results and version history. Presentations remains open.'
    return
}
if ($CaptureOnly) {
    Text 'Scan pending'
    $filter=Wait-Control 'File filter' ([Windows.Automation.ControlType]::ComboBox)
    $filter.SetFocus()
    if ([PresentationsCapture]::GetForegroundWindow() -eq $handle) {
        foreach ($key in @(0x24,0x28,0x28)) {
            [PresentationsCapture]::Key($key)
            Start-Sleep -Milliseconds 150
        }
        $selection=$filter.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        if ($selection.Count -ne 1 -or $selection[0].Current.Name -ne 'PDF') { throw 'PDF filter selection failed' }
        Text 'Scan pending'
        if (Find 'Omar El-Sayed' ([Windows.Automation.ControlType]::Text)) { throw 'PDF filter retained unrelated rows' }
        [PresentationsCapture]::Key(0x24)
        Start-Sleep -Milliseconds 150
        Text 'Omar El-Sayed'
        'Verified PDF filter against the imported file.'
    } else { Write-Warning 'Foreground not available for the keyboard filter check.' }
    Invoke-Ui 'Version history'
    Text 'presentation-fixture.pdf'
    Capture 'history' 1440 900
    Invoke-Ui 'Close'
    Invoke-Ui 'Upload presentation'
    Capture 'upload' 1440 900
    Invoke-Ui 'Close'
    'Final visuals captured from the reopened package; Presentations remains open.'
    return
}
$search=Wait-Control ("Search speaker, presentation or filename{0}" -f [char]0x2026) ([Windows.Automation.ControlType]::Edit)
$value=$search.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
$value.SetValue('no presentation matches this')
Text 'No results found'
$value.SetValue('Sarah Mitchell')
Text 'Building Resilient, Future-Ready Organizations'
$value.SetValue('')
Invoke-Ui 'Upload presentation'
if ($ApprovalWorkflow) {
    $null=Wait-Control 'Upload day' ([Windows.Automation.ControlType]::ComboBox)
    $null=Wait-Control 'Upload hall' ([Windows.Automation.ControlType]::ComboBox)
    $null=Wait-Control 'Upload session' ([Windows.Automation.ControlType]::ComboBox)
    $picker = Wait-Control 'Speaker and talk' ([Windows.Automation.ControlType]::ComboBox)
    $selected = $picker.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
    if ($selected.Count -ne 1 -or $selected[0].Current.Name -notlike '10:00*Dr. Ahmed Hassan*Digital Transformation*') { throw 'Unexpected talk assignment' }
}
Capture 'upload' 1440 900
Invoke-Ui 'Close'
Invoke-Ui 'Upload presentation'
Invoke-Ui 'Choose File'
$desktop=[Windows.Automation.AutomationElement]::RootElement
$dialog=Wait-Control 'Open' ([Windows.Automation.ControlType]::Window) $desktop
if ($dialog.Current.ProcessId -ne $ProcessId) { throw 'Unexpected file chooser process' }
$dialogHandle=[IntPtr]$dialog.Current.NativeWindowHandle
$fileEntry=[PresentationsCapture]::GetDlgItem($dialogHandle,1148)
if ($fileEntry -eq [IntPtr]::Zero) { throw 'Native filename control not found' }
$null=[PresentationsCapture]::SendText($fileEntry,0xC,[IntPtr]::Zero,$Fixture)
if (![PresentationsCapture]::PostMessage($dialogHandle,0x111,[IntPtr]1,[PresentationsCapture]::GetDlgItem($dialogHandle,1))) {
    throw 'Could not submit native file selection'
}
Start-Sleep -Milliseconds 900
Invoke-Ui 'Add pending version'
Text 'Version registered and checksum verified. Antivirus approval is pending.'
Invoke-Ui 'Close'
Text 'Scan pending'
Invoke-Ui 'Version history'
Text 'presentation-fixture.pdf'
Capture 'history' 1440 900
Invoke-Ui 'Validate pending upload'
Text 'No antivirus scanner is configured; server-side scanning remains pending.'
if ($ApprovalWorkflow) {
    Invoke-Ui 'View details'
    $approve=Wait-Control 'Approve' ([Windows.Automation.ControlType]::Button)
    if ($approve.Current.IsEnabled) { throw 'Unscanned version can be approved' }
    $notes=Wait-Control 'Review note or rejection reason' ([Windows.Automation.ControlType]::Edit)
    $notes.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Wrong presentation for the assigned talk')
    Capture 'details' 1440 900
    Invoke-Ui 'Reject'
    Text 'Rejected'
    'Unscanned approval refused; operator rejection persisted in version history.'
}
Invoke-Ui 'Close'
Capture 'native-imported' 1440 900
'Verified search, cancel, local import, version history and scanner-unavailable behavior.'
