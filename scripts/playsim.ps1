<#
.SYNOPSIS
    Plays the crossing of the forest and the log with simulated players, headless, and prints what happened.

.DESCRIPTION
    For the times nobody can play (docs/pruebas-pendientes.md). Runs res://scenes/debug/PlaySim.tscn once for each
    style (careful, normal, rushed) and each draw of companions, several Godots at a time, and prints one line each and
    the averages of every style. The same arguments give the same games. It measures; it cannot say what is fun.

.EXAMPLE
    .\scripts\playsim.ps1
    .\scripts\playsim.ps1 -Scene WallSim   # cutting a tall wall and crossing it with two companions
    .\scripts\playsim.ps1 -Scene LevelSim -Level lung   # a level, to compare with its map (levels.ps1)
    .\scripts\playsim.ps1 -Styles rushed -Chances 1,2,3 -Order close
#>
param(
    [ValidateSet('PlaySim', 'WallSim', 'LevelSim')][string]$Scene = 'PlaySim',
    [string[]]$Styles = $(if ($Scene -eq 'WallSim') { 'free', 'close' } elseif ($Scene -eq 'LevelSim') { 'patient', 'cutter', 'newcomer', 'slasher', 'hurried' } else { 'careful', 'normal', 'rushed' }),
    [int[]]$Chances = @(1, 2, 3, 4),
    [ValidateSet('free', 'close')][string]$Order = 'free',
    [string]$Level = '',
    [int]$AtOnce = 6,
    [int]$TimeoutSeconds = 120,
    [switch]$NoBuild
)

. "$PSScriptRoot\_common.ps1"
$godot = Get-GodotPath
if (-not $NoBuild) {
    Write-Step "Building the game"
    dotnet build (Join-Path $GameDir 'MiasmaGame.csproj') --nologo -v quiet
    Assert-ExitCode 'dotnet build'
}

$started = Get-Date
$waiting = New-Object System.Collections.Queue
foreach ($s in $Styles) { foreach ($c in $Chances) { $waiting.Enqueue(@{ Style = $s; Chance = $c }) } }
$running = @()
$results = @()
$problems = 0
Write-Step "Playing $($waiting.Count) games, $AtOnce at a time"
while ($waiting.Count -gt 0 -or $running.Count -gt 0) {
    while ($waiting.Count -gt 0 -and $running.Count -lt $AtOnce) {
        $game = $waiting.Dequeue()
        $env:PLAY_STYLE = $game.Style; $env:PLAY_CHANCE = $game.Chance; $env:PLAY_ORDER = $Order; $env:MIASMA_LEVEL = $Level
        $game.Out = [IO.Path]::GetTempFileName(); $game.Err = [IO.Path]::GetTempFileName(); $game.From = Get-Date
        $game.Process = Start-Process -FilePath $godot -NoNewWindow -PassThru -RedirectStandardOutput $game.Out -RedirectStandardError $game.Err `
            -ArgumentList @('--headless', '--fixed-fps', '60', '--path', "`"$GameDir`"", "res://scenes/debug/$Scene.tscn")
        $running += $game
    }
    Start-Sleep -Milliseconds 300
    $still = @()
    foreach ($game in $running) {
        if (-not $game.Process.HasExited) {
            if (((Get-Date) - $game.From).TotalSeconds -lt $TimeoutSeconds) { $still += $game; continue }
            $game.Process.Kill()
            Write-Host "TIMEOUT $($game.Style) $($game.Chance)" -ForegroundColor Red
            $problems++
        }
        $line = Get-Content $game.Out | Where-Object { $_ -match '^PLAY ' } | Select-Object -First 1
        if ($line) { $results += $line } else { Write-Host "NO RESULT $($game.Style) $($game.Chance)" -ForegroundColor Red; $problems++ }
        Get-Content $game.Err | Where-Object { $_ -match 'ERROR|Exception' } | Select-Object -First 3 | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
        Remove-Item $game.Out, $game.Err -ErrorAction SilentlyContinue
    }
    $running = $still
}
Remove-Item Env:PLAY_STYLE, Env:PLAY_CHANCE, Env:PLAY_ORDER, Env:MIASMA_LEVEL -ErrorAction SilentlyContinue

$results | Sort-Object | ForEach-Object { Write-Host $_ }
Write-Host ""
foreach ($s in $Styles) {
    $mine = @($results | Where-Object { $_ -match "style=$s " })
    if ($mine.Count -eq 0) { continue }
    $means = foreach ($key in 'time', 'log', 'waited', 'falls', 'stumbles', 'winded', 'with', 'hung', 'rescued', 'tongues', 'noticed', 'near', 'down', 'gone', 'stuck', 'crossed', 'cuts', 'empty', 'aspect', 'dissolved', 'ends', 'bitten', 'others', 'hunted') {
        if ($mine[0] -notmatch " $key=") { continue }
        $sum = ($mine | ForEach-Object { if ($_ -match " $key=([\d.]+)") { [double]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture) } } | Measure-Object -Average).Average
        "$key $([Math]::Round($sum, 1).ToString([Globalization.CultureInfo]::InvariantCulture))"
    }
    $arrived = @($mine | Where-Object { $_ -match 'arrived=True' }).Count
    Write-Host "MEAN $s`: arrived $arrived/$($mine.Count), $($means -join ', ')"
}
Write-Host ("Time: {0:0} s" -f ((Get-Date) - $started).TotalSeconds)
if ($problems) { exit 1 }
