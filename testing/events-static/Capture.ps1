param([Parameter(Mandatory=$true)][int]$TargetPid)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class CaptureAccess {
[StructLayout(LayoutKind.Sequential)]public struct RECT{public int L,T,R,B;}
[StructLayout(LayoutKind.Sequential)]public struct POINT{public int X,Y;}
[DllImport("user32.dll")]public static extern bool GetClientRect(IntPtr h,out RECT r);
[DllImport("user32.dll")]public static extern bool ClientToScreen(IntPtr h,ref POINT p);
[DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")]public static extern bool ShowWindow(IntPtr h,int n);
[DllImport("user32.dll")]public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
}
'@
$p=Get-Process -Id $TargetPid
if($p.Path -notlike '*\bin\EventsStatic\AVSystem.Desktop.exe'){throw 'Not the test application'}
[void][CaptureAccess]::SetThreadDpiAwarenessContext([IntPtr](-4))
[void][CaptureAccess]::ShowWindow($p.MainWindowHandle,9)
[void][CaptureAccess]::SetForegroundWindow($p.MainWindowHandle)
Start-Sleep -Milliseconds 700
if([CaptureAccess]::GetForegroundWindow() -ne $p.MainWindowHandle){throw 'Foreground capture blocked'}
$r=[CaptureAccess+RECT]::new();$point=[CaptureAccess+POINT]::new()
[void][CaptureAccess]::GetClientRect($p.MainWindowHandle,[ref]$r);[void][CaptureAccess]::ClientToScreen($p.MainWindowHandle,[ref]$point)
$bmp=[Drawing.Bitmap]::new($r.R,$r.B);$g=[Drawing.Graphics]::FromImage($bmp)
try{$g.CopyFromScreen($point.X,$point.Y,0,0,$bmp.Size);$bmp.Save("$PSScriptRoot/foreground-capture.png")}finally{$g.Dispose();$bmp.Dispose()}
