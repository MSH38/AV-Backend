param([Parameter(Mandatory=$true)][int]$TargetPid)
$ErrorActionPreference='Stop'
$evidenceRoot=$PSScriptRoot
$h=Get-Content (Join-Path $PSScriptRoot '../events-static/Native-Test.ps1') -Raw
$h=$h.Substring($h.IndexOf("`n")+1)
Invoke-Expression ($h.Substring(0,$h.IndexOf('$exe=')))
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class ParityWindow {
 [DllImport("user32.dll")]public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int z,bool p);
 [DllImport("user32.dll")]public static extern uint GetDpiForWindow(IntPtr h);
 [DllImport("user32.dll")]public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
}
'@
[void][ParityWindow]::SetThreadDpiAwarenessContext([IntPtr](-4))
$app=Get-Process -Id $TargetPid
if($app.Path -notlike '*\bin\TimersParityFinal\AVSystem.Desktop.exe'){throw 'Wrong binary'}
$root=[System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
$begin=$h.IndexOf('function Nodes');$end=$h.IndexOf("`nClick 'Events'")
Invoke-Expression ($h.Substring($begin,$end-$begin).Replace('$PSScriptRoot','$evidenceRoot'))
$metadata=@()
foreach($width in @(1360,600)) {
 [void][ParityWindow]::MoveWindow($app.MainWindowHandle,10,10,$width+16,1039,$true)
 Start-Sleep -Milliseconds 700
 $r=[MockCapture+RECT]::new();[void][MockCapture]::GetClientRect($app.MainWindowHandle,[ref]$r)
 $metadata+=@{width=$r.R;height=$r.B;dpi=[ParityWindow]::GetDpiForWindow($app.MainWindowHandle);pid=$app.Id}
 Capture "native-$width"
}
$metadata | ConvertTo-Json | Set-Content (Join-Path $PSScriptRoot 'capture-metadata.json')
[void][ParityWindow]::MoveWindow($app.MainWindowHandle,10,10,1376,1039,$true)
