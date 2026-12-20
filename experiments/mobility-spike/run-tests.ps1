<#
 Builds the spike and runs the mobility tests headless at a fixed 60 Hz tick (no window, no real time).
 Exit code: 0 = all passed, 1 = failures. Usage: ./run-tests.ps1 [-Filter Substring]
#>
param([string]$Filter = "")
$ErrorActionPreference = "Stop"
$godot = $env:GODOT
if (-not $godot) { $godot = [Environment]::GetEnvironmentVariable("GODOT", "User") }
if (-not $godot) { throw "Set the GODOT environment variable to the Godot .NET console executable." }

Push-Location $PSScriptRoot
try {
    dotnet build --nologo -v q
    if ($LASTEXITCODE -ne 0) { exit 1 }
    if (-not (Test-Path ".godot/imported")) { & $godot --headless --path . --import | Out-Null }
    $extra = @(); if ($Filter) { $extra = @("--", "--filter=$Filter") }
    & $godot --headless --path . --fixed-fps 60 res://Runner/TestRunner.tscn @extra
    exit $LASTEXITCODE
} finally { Pop-Location }
