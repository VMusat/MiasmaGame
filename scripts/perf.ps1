<#
.SYNOPSIS
    Measures frame times of the forest in a window (vsync off) and prints percentiles (risk G5).

.DESCRIPTION
    Runs res://scenes/debug/PerfRun.tscn: the player sprints through the densest forest while the camera turns.
    Prints one PERF line per resolution: average fps, p50/p95/p99/max frame time in ms, draw calls.
    Budget for Milestone 1: p95 < 12 ms.

.EXAMPLE
    .\scripts\perf.ps1
    .\scripts\perf.ps1 -Resolutions 1920x1080
#>
param(
    [string[]]$Resolutions = @('1280x720', '1920x1080'),
    [int]$TimeoutSeconds = 120,
    # Milestone 3 fog experiment (risk S4): A = no volumetric fog, B = 3D texture, C = fog shader. Empty = as the game is.
    [string]$Variant = '',
    [switch]$NoBuild
)

. "$PSScriptRoot\_common.ps1"
$godot = Get-GodotPath

if (-not $NoBuild) {
    Write-Step "Building the game"
    dotnet build (Join-Path $GameDir 'MiasmaGame.csproj') --nologo -v quiet
    Assert-ExitCode 'dotnet build'
}

$env:MIASMA_FOG = $Variant
foreach ($resolution in $Resolutions) {
    Write-Step "Measuring at $resolution"
    $out = [IO.Path]::GetTempFileName()
    $err = [IO.Path]::GetTempFileName()
    try {
        $process = Start-Process -FilePath $godot -NoNewWindow -PassThru -RedirectStandardOutput $out -RedirectStandardError $err `
            -ArgumentList @('--path', "`"$GameDir`"", 'res://scenes/debug/PerfRun.tscn', '--resolution', $resolution)
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) { $process.Kill(); Write-Host "TIMEOUT" -ForegroundColor Red; exit 2 }
        Get-Content $out, $err | Where-Object { $_ -match '^PERF|^FOG|ERROR' } | ForEach-Object { Write-Host $_ }
    }
    finally {
        Remove-Item $out, $err -ErrorAction SilentlyContinue
    }
}
