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
    .\scripts\perf.ps1 -Scene cut -Resolutions 1920x1080   # reading and cutting a tall wall over and over
#>
param(
    [string[]]$Resolutions = @('1280x720', '1920x1080'),
    [ValidateSet('route', 'cut')][string]$Scene = 'route',
    [string]$Level = '',   # a level (lung, river, eye) instead of the test forest
    [int]$Seconds = 30,
    [int]$TimeoutSeconds = 120,
    [switch]$Memory,   # also what fills .NET's memory and when it is collected (slower: do not compare its times)
    [switch]$NoBuild
)

. "$PSScriptRoot\_common.ps1"
$godot = Get-GodotPath

if (-not $NoBuild) {
    Write-Step "Building the game"
    dotnet build (Join-Path $GameDir 'MiasmaGame.csproj') --nologo -v quiet
    Assert-ExitCode 'dotnet build'
}

$env:PERF_SCENE = $Scene; $env:MIASMA_LEVEL = $Level; $env:PERF_SECONDS = $Seconds
$env:PERF_MEMORY = if ($Memory) { '1' } else { '' }
foreach ($resolution in $Resolutions) {
    Write-Step "Measuring at $resolution"
    $out = [IO.Path]::GetTempFileName()
    $err = [IO.Path]::GetTempFileName()
    try {
        $process = Start-Process -FilePath $godot -NoNewWindow -PassThru -RedirectStandardOutput $out -RedirectStandardError $err `
            -ArgumentList @('--path', "`"$GameDir`"", 'res://scenes/debug/PerfRun.tscn', '--resolution', $resolution)
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) { $process.Kill(); Write-Host "TIMEOUT" -ForegroundColor Red; exit 2 }
        $lines = Get-Content $out, $err
        # A shader that does not compile draws nothing: the times would look good and mean nothing.
        if ($lines -match 'SHADER ERROR') { $lines | Where-Object { $_ -match 'SHADER ERROR' } | ForEach-Object { Write-Host "PERF resolution=INVALID $_" -ForegroundColor Red }; exit 1 }
        $lines | Where-Object { $_ -match '^PERF|ERROR' } | ForEach-Object { Write-Host $_ }
    }
    finally {
        Remove-Item $out, $err -ErrorAction SilentlyContinue
    }
}
Remove-Item Env:PERF_SCENE, Env:PERF_MEMORY, Env:MIASMA_LEVEL, Env:PERF_SECONDS -ErrorAction SilentlyContinue
