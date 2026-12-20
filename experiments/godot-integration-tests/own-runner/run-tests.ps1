<#
 Builds the C# project and runs the integration tests headless.
 Exit code: 0 = all passed, 1 = failures. Usage: ./run-tests.ps1 [-Filter Substring]
 Godot path comes from $env:GODOT (console exe) or user env var GODOT.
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
    # Needed once on a fresh clone (creates .godot/ and imports resources).
    if (-not (Test-Path ".godot/imported")) { & $godot --headless --path . --import | Out-Null }
    $extra = @(); if ($Filter) { $extra = @("--", "--filter=$Filter") }
    & $godot --headless --path . res://TestRunner.tscn @extra
    exit $LASTEXITCODE
} finally { Pop-Location }
