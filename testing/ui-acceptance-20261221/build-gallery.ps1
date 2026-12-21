$ErrorActionPreference = 'Stop'
$routes = @('overview','events','live-control','agenda','presentations','speakers','devices','synchronization','readiness','outputs','timers','recovery','audit','users','settings')
$tabs = @('summary','agenda','speakers','presentations','devices','readiness','recovery','audit')
$items = [System.Collections.Generic.List[object]]::new()
foreach ($size in @('1366x768','1920x1080')) { foreach ($route in $routes) { $items.Add([pscustomobject]@{Group='Route';Name=$route;Size=$size;Lovable="lovable-$route-$size.png";Native="native-$route-$size.png"}) } }
foreach ($tab in $tabs) { $items.Add([pscustomobject]@{Group='Event detail tab';Name=$tab;Size='1366x768';Lovable="lovable-event-$tab-1366x768.png";Native="native-event-$tab-1366x768.png"}) }
$cards = foreach ($item in $items) { "<section><h2>$($item.Group): $($item.Name) <small>$($item.Size)</small></h2><div class='pair'><figure><figcaption>Lovable</figcaption><img src='$($item.Lovable)' loading='lazy'></figure><figure><figcaption>Native WPF</figcaption><img src='$($item.Native)' loading='lazy'></figure></div></section>" }
$html = @"
<!doctype html><meta charset='utf-8'><title>Technite Lovable UI Acceptance Gallery</title>
<style>body{font:14px Manrope,Arial,sans-serif;background:#f5f7f9;color:#1b212f;margin:24px}h1{font-size:26px}h2{font-size:15px;margin:0 0 8px}small{color:#69727f;font-weight:400}.gallery{display:grid;grid-template-columns:repeat(auto-fit,minmax(620px,1fr));gap:18px}section{background:#fff;border:1px solid #dce1e6;border-radius:8px;padding:12px}.pair{display:grid;grid-template-columns:1fr 1fr;gap:10px}figure{margin:0}figcaption{font-size:11px;color:#69727f;margin-bottom:5px}img{width:100%;height:auto;border:1px solid #dce1e6;display:block}</style>
<h1>Technite Lovable UI Acceptance Gallery</h1><p>Matched route captures at 1366×768 and 1920×1080, plus all Event detail tabs at 1366×768. Lovable is the reference; native is the WPF implementation.</p><div class='gallery'>
$($cards -join "`n")
</div>
"@
Set-Content -LiteralPath (Join-Path $PSScriptRoot 'visual-comparison-gallery.html') -Value $html -Encoding UTF8
Write-Output "Generated $($items.Count) side-by-side comparisons."
