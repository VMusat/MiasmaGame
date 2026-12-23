<#
.SYNOPSIS
    Films a Godot scene and leaves a small MP4 with sound in captures/, plus a contact sheet.

.DESCRIPTION
    Godot's Movie Maker writes an AVI at a fixed frame rate (reproducible, not in real time) and ffmpeg turns it into
    MP4. The AVI is deleted afterwards. Scenes read their options from environment variables (see each scene's script).

.EXAMPLE
    $env:CUT_STAGE = 'hollow'; .\scripts\film.ps1 -Scene CutStage -Seconds 12 -Name cut_hollow
#>
param(
    [string]$Scene = 'CutStage',
    [double]$Seconds = 12,
    [string]$Name = $Scene,
    [int]$Fps = 30,
    [string]$Resolution = '1280x720',
    [string]$Tiles = '4x3',
    [switch]$NoBuild
)

. "$PSScriptRoot\_common.ps1"
$godot = Get-GodotPath
if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) { throw 'ffmpeg is not installed (winget install Gyan.FFmpeg).' }
if (-not $NoBuild) {
    dotnet build (Join-Path $GameDir 'MiasmaGame.csproj') --nologo -v quiet
    Assert-ExitCode 'dotnet build'
}
$dir = Join-Path $RepoRoot 'captures'
New-Item -ItemType Directory -Force $dir | Out-Null
$avi = Join-Path $dir "$Name.avi"; $mp4 = Join-Path $dir "$Name.mp4"; $jpg = Join-Path $dir "$Name.jpg"
$frames = [int]($Seconds * $Fps)
$log = [IO.Path]::GetTempFileName()
$p = Start-Process -FilePath $godot -NoNewWindow -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err" -ArgumentList @(
    '--path', "`"$GameDir`"", '--resolution', $Resolution, '--fixed-fps', $Fps, '--quit-after', $frames, '--write-movie', "`"$avi`"", "res://scenes/debug/$Scene.tscn")
if (-not $p.WaitForExit(180000)) { $p.Kill(); throw 'Filming took too long.' }
Get-Content $log, "$log.err" | Where-Object { $_ -match '^(STROKE|CUT|PLAY)|ERROR|Exception' } | Select-Object -First 70 | ForEach-Object { Write-Host $_ }
Remove-Item $log, "$log.err" -ErrorAction SilentlyContinue
$cols, $rows = $Tiles.Split('x')
$every = [Math]::Max(1, [int]($frames / ([int]$cols * [int]$rows)))
ffmpeg -y -loglevel error -i $avi -c:v libx264 -crf 24 -preset fast -pix_fmt yuv420p -c:a aac -movflags +faststart $mp4
ffmpeg -y -loglevel error -i $avi -vf "select='not(mod(n\,$every))',scale=480:-1,tile=$Tiles" -frames:v 1 -fps_mode passthrough $jpg
Remove-Item $avi
Write-Host "$mp4 ($([Math]::Round((Get-Item $mp4).Length / 1MB, 1)) MB)"
