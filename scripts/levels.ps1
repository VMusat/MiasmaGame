# Simulates, scores and draws the levels in levels/. Maps go to captures/levels/<id>.png.
#   .\scripts\levels.ps1                     all of them
#   .\scripts\levels.ps1 -Levels ford,eye    only those
#   .\scripts\levels.ps1 -Trips 0            only the maps, no simulated players (seconds)
#   .\scripts\levels.ps1 -Region            only the map of the region: captures/levels/twisted_wood.png
#   .\scripts\levels.ps1 -Export              first writes levels/*.json from their scenes (game/scenes/levels), which are the original
# Fails if a level breaks a rule of docs/tech/levels.md. About a minute for the six.
param([string[]]$Levels = @(), [int]$Trips = 8, [switch]$Export, [switch]$Region)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    if ($Export) {
        . "$PSScriptRoot\_common.ps1"
        dotnet build (Join-Path $GameDir 'MiasmaGame.csproj') --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'The game does not build.' }
        $env:LEVELS_DO = 'export'; $env:LEVELS_ONLY = $Levels -join ','
        & (Get-GodotPath) --headless --path $GameDir --quit-after 600 res://scenes/debug/LevelFiles.tscn | Where-Object { $_ -match '^LEVEL' }
        $exported = $LASTEXITCODE
        Remove-Item Env:LEVELS_DO, Env:LEVELS_ONLY -ErrorAction SilentlyContinue
        if ($exported -ne 0) { throw 'The scenes could not be exported.' }
    }
    if ($Region) {
        dotnet build tools/LevelWorkshop -c Release --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'The workshop does not build.' }
        foreach ($file in Get-ChildItem levels/regions -Filter *.json) {
            $data = Join-Path $root "captures/levels/regions/$($file.BaseName)"
            dotnet tools/LevelWorkshop/bin/Release/net10.0/LevelWorkshop.dll region $data $file.FullName
            if ($LASTEXITCODE -ne 0) { throw 'The region could not be built.' }
            python tools/LevelWorkshop/draw_region.py $data (Join-Path $root "captures/levels/$($file.BaseName).png")
            if ($LASTEXITCODE -ne 0) { throw 'The map could not be drawn.' }
        }
        exit 0
    }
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
