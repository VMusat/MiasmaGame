# Simulates, scores and draws the levels in levels/. Maps go to captures/levels/<id>.png.
#   .\scripts\levels.ps1                     all of them
#   .\scripts\levels.ps1 -Levels ford,eye    only those
#   .\scripts\levels.ps1 -Trips 0            only the maps, no simulated players (seconds)
# Fails if a level breaks a rule of docs/tech/levels.md. About a minute for the six.
param([string[]]$Levels = @(), [int]$Trips = 8)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $files = Get-ChildItem levels -Filter *.json | Where-Object { $Levels.Count -eq 0 -or $Levels -contains $_.BaseName }
    if (-not $files) { throw "No such level." }
    dotnet build tools/LevelWorkshop -c Release --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The workshop does not build.' }
    $data = Join-Path $root 'captures/levels/data'
    New-Item -ItemType Directory -Force $data | Out-Null
    dotnet tools/LevelWorkshop/bin/Release/net10.0/LevelWorkshop.dll $data $Trips $files.FullName
    $score = $LASTEXITCODE
    python tools/LevelWorkshop/draw_levels.py $data (Join-Path $root 'captures/levels') $files.BaseName
    if ($LASTEXITCODE -ne 0) { throw 'The maps could not be drawn.' }
    exit $score
} finally { Pop-Location }
