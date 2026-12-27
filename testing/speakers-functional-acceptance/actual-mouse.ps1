param([int]$ProcessId,[string]$Name,[string]$Id,[switch]$Inspect)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class OwnerMouse{
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool attach);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
 public static bool Focus(IntPtr h){uint p;uint active=GetWindowThreadProcessId(GetForegroundWindow(),out p);uint own=GetCurrentThreadId();bool attached=active!=0&&active!=own&&AttachThreadInput(own,active,true);try{BringWindowToTop(h);SetForegroundWindow(h);}finally{if(attached)AttachThreadInput(own,active,false);}return GetForegroundWindow()==h;}
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint x,uint y,uint d,UIntPtr e);
}
'@
$p=Get-Process -Id $ProcessId
$root=[Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
if(!$Inspect){
 $property=if($Id){[Windows.Automation.AutomationElement]::AutomationIdProperty}else{[Windows.Automation.AutomationElement]::NameProperty}
 $value=if($Id){$Id}else{$Name}
 $conditions=[Windows.Automation.Condition[]]@([Windows.Automation.PropertyCondition]::new($property,$value),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button))
 $x=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.AndCondition]::new($conditions))
 if(!$x -or !$x.Current.IsEnabled){throw "Button unavailable: $value"}
 $r=$x.Current.BoundingRectangle
 if($r.IsEmpty -or $x.Current.IsOffscreen){throw "Button not visible: $value"}
 if(![OwnerMouse]::Focus($p.MainWindowHandle)){throw 'Target window could not acquire foreground focus; no mouse input sent'}
 [OwnerMouse]::SetCursorPos([int]($r.Left+$r.Width/2),[int]($r.Top+$r.Height/2))|Out-Null
 [OwnerMouse]::mouse_event(2,0,0,0,[UIntPtr]::Zero)
 [OwnerMouse]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
 Start-Sleep -Milliseconds 1000
}
$root=[Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$t=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text)
$root.FindAll([Windows.Automation.TreeScope]::Descendants,$t)|ForEach-Object {$_.Current.Name}|Select-Object -Last 22
