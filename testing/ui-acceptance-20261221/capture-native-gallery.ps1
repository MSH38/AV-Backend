$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Runtime.InteropServices;
public static class GalleryCapture {
  [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out Rect r);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect r);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hgt, bool repaint);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  public static void SetClientSize(IntPtr h, int width, int height) {
    Rect c, w; GetClientRect(h, out c); GetWindowRect(h, out w);
    MoveWindow(h, 0, 0, width + (w.Right-w.Left) - (c.Right-c.Left), height + (w.Bottom-w.Top) - (c.Bottom-c.Top), true);
  }
  public static void Capture(IntPtr h, string file) {
    Rect r; GetClientRect(h, out r);
    using (var b = new Bitmap(r.Right, r.Bottom)) using (var g = Graphics.FromImage(b)) {
      var dc = g.GetHdc(); try { if (!PrintWindow(h, dc, 3)) throw new Exception("PrintWindow failed"); } finally { g.ReleaseHdc(dc); }
      b.Save(file, System.Drawing.Imaging.ImageFormat.Png);
    }
  }
}
'@
$root = [System.Windows.Automation.AutomationElement]::FromHandle((Get-Process AVSystem.Desktop | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1).MainWindowHandle)
$process = Get-Process AVSystem.Desktop | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1
$routes = @('Overview','Events','Live Control','Agenda','Presentations','Speakers','Devices','Synchronization','Readiness','OBS & Outputs','Timers & Cues','Recovery','Audit Log','Users & Roles','Settings')
function FindButton([string]$name) {
  $condition = New-Object System.Windows.Automation.AndCondition(
    (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)),
    (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)))
  return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
}
foreach ($size in @(@{Name='1366x768';Width=1366;Height=768},@{Name='1920x1080';Width=1920;Height=1080})) {
  [GalleryCapture]::SetClientSize($process.MainWindowHandle,$size.Width,$size.Height)
  Start-Sleep -Milliseconds 500
  foreach ($route in $routes) {
    $button = FindButton $route
    if (-not $button) { throw "Route button not found: $route" }
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 350
    $safe = $route.ToLowerInvariant().Replace(' & ','-').Replace(' ','-')
    [GalleryCapture]::Capture($process.MainWindowHandle,(Join-Path $PSScriptRoot "native-$safe-$($size.Name).png"))
  }
  $events = FindButton 'Events'
  $events.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  Start-Sleep -Milliseconds 350
  foreach ($tab in @('Summary','Agenda','Speakers','Presentations','Devices','Readiness','Recovery','Audit')) {
    $button = FindButton "Event details $tab"
    if (-not $button) { throw "Event detail tab not found: $tab" }
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 250
    [GalleryCapture]::Capture($process.MainWindowHandle,(Join-Path $PSScriptRoot "native-event-$($tab.ToLowerInvariant())-$($size.Name).png"))
  }
}
Write-Output "Captured $($routes.Count * 2) native route screenshots and 16 event-tab screenshots."
