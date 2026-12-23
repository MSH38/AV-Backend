$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class AgendaOnlyCapture {
 [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; }
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h,out Rect r);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out Rect r);
 [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int hgt,bool repaint);
 [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 public static void SetSize(IntPtr h,int width,int height){Rect c,w;GetClientRect(h,out c);GetWindowRect(h,out w);MoveWindow(h,0,0,width+(w.Right-w.Left)-(c.Right-c.Left),height+(w.Bottom-w.Top)-(c.Bottom-c.Top),true);}
 public static void Capture(IntPtr h,string f){Rect r;GetClientRect(h,out r);using(var b=new Bitmap(r.Right,r.Bottom))using(var g=Graphics.FromImage(b)){var dc=g.GetHdc();try{if(!PrintWindow(h,dc,3))throw new Exception("PrintWindow failed");}finally{g.ReleaseHdc(dc);}b.Save(f,System.Drawing.Imaging.ImageFormat.Png);}}
}
'@
$p = Get-Process AVSystem.Desktop | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1
$root = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$buttonCondition = New-Object System.Windows.Automation.AndCondition(
 (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'Agenda')),
 (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)))
foreach($size in @(@{Name='1366x768';Width=1366;Height=768},@{Name='1440x900';Width=1440;Height=900},@{Name='1920x1080';Width=1920;Height=1080})) {
 [AgendaOnlyCapture]::SetSize($p.MainWindowHandle,$size.Width,$size.Height); Start-Sleep -Milliseconds 900
 $button=$root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$buttonCondition)
 $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 900
 [AgendaOnlyCapture]::Capture($p.MainWindowHandle,(Join-Path $PSScriptRoot ("native-agenda-$($size.Name)-fresh.png")))
}
Write-Output 'Captured Agenda screenshots.'
