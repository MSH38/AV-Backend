param([Parameter(Mandatory)][int]$ProcessId, [Parameter(Mandatory)][string]$OutputFile, [switch]$CurrentState,
    [string]$SpeakerId = 'EVT-2026-042-SPK-01', [string]$ExpectedCaption = 'Choose a talk')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class SpeakerCapture {
 [StructLayout(LayoutKind.Sequential)] public struct R { public int Left,Top,Right,Bottom; }
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h,out R r);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out R r);
 [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int height,bool redraw);
 [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 public static void Resize(IntPtr h) { R c,w; GetClientRect(h,out c); GetWindowRect(h,out w); MoveWindow(h,0,0,1440+w.Right-w.Left-c.Right,900+w.Bottom-w.Top-c.Bottom,true); }
 public static void Save(IntPtr h,string path) { R c; GetClientRect(h,out c); if(c.Right!=1440||c.Bottom!=900)throw new Exception("Client dimensions differ"); using(var b=new Bitmap(c.Right,c.Bottom)) using(var g=Graphics.FromImage(b)){var dc=g.GetHdc();try{if(!PrintWindow(h,dc,3))throw new Exception("Capture failed");}finally{g.ReleaseHdc(dc);} var colors=new System.Collections.Generic.HashSet<int>();for(int y=0;y<c.Bottom;y+=17)for(int x=0;x<c.Right;x+=17)colors.Add(b.GetPixel(x,y).ToArgb());if(colors.Count<16)throw new Exception("Blank/compositor-only capture");b.Save(path,System.Drawing.Imaging.ImageFormat.Png);} }
}
'@
$process=Get-Process -Id $ProcessId
$handle=$process.MainWindowHandle
if (!$CurrentState) { [SpeakerCapture]::Resize($handle) }
Start-Sleep -Milliseconds 500
$root=[Windows.Automation.AutomationElement]::FromHandle($handle)
$conditions=[Windows.Automation.Condition[]]@(
 [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'Speakers'),
 [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button))
$nav=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.AndCondition]::new($conditions))
if (!$CurrentState) { $nav.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
for($i=0;$i -lt 100;$i++){
 $condition = if ($CurrentState) {
    [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$ExpectedCaption)
 } else {
    [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,('Speaker:' + $SpeakerId))
 }
 if($root.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)){break}
 Start-Sleep -Milliseconds 100
}
if($i -eq 100){throw 'Corrected speaker directory did not load'}
Start-Sleep -Milliseconds 700
[SpeakerCapture]::Save($handle,$OutputFile)
Write-Output "Verified exact process $ProcessId, 1440x900 client, nonblank native capture."
