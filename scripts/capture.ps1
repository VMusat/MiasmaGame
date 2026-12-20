<#
.SYNOPSIS
    Runs a Godot scene in a window for a few seconds and saves screenshots with Godot's Movie Maker mode.

.DESCRIPTION
    Movie Maker renders at a fixed frame rate, so captures are reproducible even on a slow machine.
    Frames go to captures/<scene>-<timestamp>/ (ignored by git). Only one frame out of every -Keep frames
    is kept; the rest are deleted, and only inside the folder this run created.

.EXAMPLE
    .\scripts\capture.ps1
    .\scripts\capture.ps1 -Scene res://scenes/debug/CameraTour.tscn -Seconds 5 -Fps 30 -Keep 30
#>
param(
    [string]$Scene = 'res://scenes/world/Forest.tscn',
    [double]$Seconds = 3,
    [int]$Fps = 30,
    [int]$Keep = 15,
    [string]$Resolution = '1280x720',
    [switch]$NoBuild
)

. "$PSScriptRoot\_common.ps1"

if ($Keep -lt 1) { throw "-Keep must be 1 or more." }
$godot = Get-GodotPath
$frames = [int][Math]::Ceiling($Seconds * $Fps)

if (-not $NoBuild) {
    Write-Step "Building the game"
    dotnet build (Join-Path $GameDir 'MiasmaGame.csproj') --nologo -v quiet
    Assert-ExitCode 'dotnet build'
}

$sceneName = [IO.Path]::GetFileNameWithoutExtension($Scene)
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$outDir = Join-Path $RepoRoot "captures\$sceneName-$stamp"
New-Item -ItemType Directory -Force $outDir | Out-Null

Write-Step "Capturing $Scene ($frames frames at $Fps fps)"
& $godot --path $GameDir $Scene --resolution $Resolution `
    --write-movie (Join-Path $outDir 'frame.png') --fixed-fps $Fps --quit-after $frames 2>&1 |
    Where-Object { $_ -match 'ERROR|WARNING|SCRIPT' } | ForEach-Object { Write-Host $_ }
Assert-ExitCode 'Godot Movie Maker capture'

# Keep one frame out of every $Keep (plus the last one); delete the rest, only inside $outDir.
$all = @(Get-ChildItem -LiteralPath $outDir -Filter 'frame*.png' | Sort-Object Name)
$kept = @()
for ($i = 0; $i -lt $all.Count; $i++) {
    if (($i % $Keep) -eq 0 -or $i -eq $all.Count - 1) { $kept += $all[$i] }
    else { Remove-Item -LiteralPath $all[$i].FullName }
}
Get-ChildItem -LiteralPath $outDir -Filter '*.wav' | Remove-Item

Write-Step "Saved $($kept.Count) of $($all.Count) frames in $outDir"
$kept | ForEach-Object { Write-Host "  $($_.FullName)" }
if ($all.Count -eq 0) { Write-Host "No frames were written." -ForegroundColor Red; exit 1 }
