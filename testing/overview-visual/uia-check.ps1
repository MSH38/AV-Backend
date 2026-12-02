param([string]$InvokeName = '', [string]$OutputPath = '', [switch]$ScrollBottom, [switch]$ScrollTop)
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$process = Get-Process AVSystem.Desktop | Where-Object { $_.Path -eq 'D:\Workshop\AV-System\AV-Backend\src\AVSystem.Desktop\bin\Visual\AVSystem.Desktop.exe' } | Select-Object -First 1
if (!$process -or !$process.MainWindowHandle) { throw 'Visual WPF process/window not found' }
Add-Type 'using System; using System.Runtime.InteropServices; public static class TestWindow { [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int command); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); }'
[TestWindow]::ShowWindow($process.MainWindowHandle,9) | Out-Null
[TestWindow]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 250
$root = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
if ($InvokeName) {
    $condition = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $InvokeName)
    $element = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition) | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button } | Select-Object -First 1
    if (!$element) { throw "Button not found: $InvokeName" }
    $pattern = $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $pattern.Invoke()
    Start-Sleep -Milliseconds 400
}
$elements = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)
if ($ScrollBottom -or $ScrollTop) {
    foreach ($element in $elements) {
        $scroll=$null
        if ($element.Current.BoundingRectangle.Width -gt 500 -and $element.TryGetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern,[ref]$scroll) -and $scroll.Current.VerticallyScrollable) {
            $scroll.SetScrollPercent(-1, $(if($ScrollTop){0}else{100})); Start-Sleep -Milliseconds 300; break
        }
    }
}
$result = @($elements | ForEach-Object { $current=$_.Current; $rect=$current.BoundingRectangle; [pscustomobject]@{name=$current.Name;type=$current.ControlType.ProgrammaticName;x=$rect.X;y=$rect.Y;width=$rect.Width;height=$rect.Height;offscreen=$current.IsOffscreen} })
if ($OutputPath) { $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $OutputPath -Encoding UTF8 }
$result | Where-Object { $_.name -in @('Overview','Events','Control Room Overview','Collapse sidebar','Expand sidebar','Notifications','Help','User profile','12:34') } | Format-Table -AutoSize
