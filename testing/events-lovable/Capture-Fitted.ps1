param([int]$TargetPid=6080)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing,System.Windows.Forms
Add-Type -ReferencedAssemblies System.Drawing,System.Windows.Forms @'
using System;using System.Drawing;using System.Windows.Forms;using System.Runtime.InteropServices;using System.Threading;
public static class FittedCapture {
 [StructLayout(LayoutKind.Sequential)]public struct R{public int L,T,Rt,B;}
 [DllImport("user32.dll")]static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
 [DllImport("user32.dll")]static extern bool MoveWindow(IntPtr h,int x,int y,int w,int z,bool repaint);
 [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr h,out R r);
 [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr h,IntPtr dc,uint f);
 [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int n);
 public static string Capture(IntPtr h,string file) {
  var previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
  try {
   var area=Screen.PrimaryScreen.WorkingArea;
   ShowWindow(h,9);SetForegroundWindow(h);
   MoveWindow(h,area.X,area.Y,Math.Min(2064,area.Width),Math.Min(1288,area.Height),true);Thread.Sleep(700);
   R r;GetClientRect(h,out r);
   using(var bitmap=new Bitmap(r.Rt,r.B))using(var graphics=Graphics.FromImage(bitmap)){
    var dc=graphics.GetHdc();bool ok;try{ok=PrintWindow(h,dc,3);}finally{graphics.ReleaseHdc(dc);}
    if(!ok)throw new Exception("PrintWindow rejected");bitmap.Save(file);
   }
   return "width="+r.Rt+",height="+r.B+",dpi="+GetDpiForWindow(h);
  }finally{SetThreadDpiAwarenessContext(previous);}
 }
}
'@
$p=Get-Process -Id $TargetPid
if($p.Path -notlike '*\bin\EventsLovable\AVSystem.Desktop.exe'){throw 'Not the verified Events build'}
[FittedCapture]::Capture($p.MainWindowHandle,(Join-Path $PSScriptRoot 'native-final.png')) | Tee-Object (Join-Path $PSScriptRoot 'final-dimensions.txt')
