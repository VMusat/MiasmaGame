<#
.SYNOPSIS
    Runs every automated test without a screen: the simulation core (xUnit) and the Godot
    integration tests (GdUnit4Net, headless Godot).

.DESCRIPTION
    1. Imports the Godot project headless if it has never been imported (fresh clone).
    2. Runs `dotnet test` on the whole solution. GdUnit4Net starts Godot with --headless
       (see game/tests/godot.runsettings).
    3. On full runs (no extra arguments), checks every scene for editor warnings (check-scenes.ps1).
    Extra arguments are passed to `dotnet test`. Exits with a non-zero code if anything fails.

.EXAMPLE
    .\scripts\test.ps1
    .\scripts\test.ps1 --filter "Category=Performance"
#>

. "$PSScriptRoot\_common.ps1"

$godot = Get-GodotPath
# GdUnit4Net finds Godot through GODOT_BIN.
if (-not $env:GODOT_BIN) { $env:GODOT_BIN = $godot }

if (-not (Test-Path (Join-Path $GameDir '.godot\imported'))) {
    Write-Step "Importing the Godot project (first run)"
    & $godot --headless --path $GameDir --import 2>&1 | Out-Null
    Assert-ExitCode 'Godot import'
}

Write-Step "Running all tests (core + Godot integration, headless)"
dotnet test $SolutionPath --nologo @args
Assert-ExitCode 'dotnet test'

# Scene warnings only on full runs (a filter means a targeted run).
if ($args.Count -eq 0) {
    & "$PSScriptRoot\check-scenes.ps1" -NoBuild
    Assert-ExitCode 'scene check'
}

Write-Host ""
Write-Host "All tests passed." -ForegroundColor Green
