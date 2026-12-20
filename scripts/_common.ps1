# Shared helpers for the scripts in this folder. Dot-source it: . "$PSScriptRoot\_common.ps1"

$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
$GameDir = Join-Path $RepoRoot 'game'
$SolutionPath = Join-Path $RepoRoot 'MiasmaGame.sln'

# Refresh PATH so tools installed after this shell started (e.g. the .NET SDK) are found.
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')

function Get-GodotPath {
    # GODOT points to the console build of Godot .NET (see docs/setup.md).
    $godot = $env:GODOT
    if (-not $godot) { $godot = [Environment]::GetEnvironmentVariable('GODOT', 'User') }
    if (-not $godot -or -not (Test-Path $godot)) {
        throw "Godot not found. Set the GODOT environment variable to the Godot .NET console executable (see docs/setup.md)."
    }
    return $godot
}

function Write-Step([string]$message) {
    Write-Host ""
    Write-Host "==> $message" -ForegroundColor Cyan
}

function Assert-ExitCode([string]$what) {
    if ($LASTEXITCODE -ne 0) {
        Write-Host "FAILED: $what (exit code $LASTEXITCODE)" -ForegroundColor Red
        exit $LASTEXITCODE
    }
}
