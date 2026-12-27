param([Parameter(Mandatory)][string]$FixtureRoot)
$ErrorActionPreference='Stop'
if(Get-Process POWERPNT -ErrorAction SilentlyContinue){throw 'PowerPoint is already running; do not interrupt an existing presentation'}
if(Test-Path (Join-Path $FixtureRoot 'historical-v1.pptx')){throw 'Refusing to overwrite an existing fixture'}
New-Item -ItemType Directory -Path $FixtureRoot -Force|Out-Null
$app=New-Object -ComObject PowerPoint.Application
$app.AutomationSecurity=3
try{
 foreach($version in 1..3){
  $deck=$app.Presentations.Add(0)
  try{
   $slide=$deck.Slides.Add(1,12)
   $shape=$slide.Shapes.AddTextbox(1,40,80,850,200)
   $shape.TextFrame.TextRange.Text="TECHNITE HISTORICAL FIXTURE VERSION $version`r`nUNIQUE-CONTENT-HISTORY-V$version`r`nIsolated fictional acceptance deck - no production content"
   $shape.TextFrame.TextRange.Font.Size=28
   $shape.TextFrame.TextRange.Font.Color.RGB=@(255,32768,16711680)[$version-1]
   $deck.SaveAs((Join-Path $FixtureRoot "historical-v$version.pptx"),24)
  }finally{$deck.Close()}
 }
}finally{if($app.Presentations.Count -eq 0){$app.Quit()};[void][Runtime.InteropServices.Marshal]::ReleaseComObject($app)}
Get-ChildItem $FixtureRoot -Filter '*.pptx' | Select-Object Name,Length
