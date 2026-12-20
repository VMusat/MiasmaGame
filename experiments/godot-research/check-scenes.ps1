<#
.SYNOPSIS
    Lints Godot scenes headless: reports the same node configuration warnings the editor shows
    (yellow triangles), plus load/parse errors. Exit code 1 on any problem.
.EXAMPLE
    .\check-scenes.ps1 -Project E:\MiasmaGame\game
    .\check-scenes.ps1 -Project E:\MiasmaGame\game -Scenes res://scenes/Main.tscn -NoBuild
.NOTES
    Needs the addon addons/scene_check/ enabled in project.godot ([editor_plugins]).
    Do not run while the same project is open in a Godot editor (both would write .godot/).
#>
param(
    [string]$Project = (Join-Path $PSScriptRoot 'cs'),
    [string[]]$Scenes = @(),
    [switch]$NoBuild,
    [int]$TimeoutSeconds = 120
)
$godot = $env:GODOT
if (-not $godot) { throw 'GODOT environment variable is not set.' }
if (-not $NoBuild) {
    $csproj = Get-ChildItem $Project -Filter *.csproj | Select-Object -First 1
    if ($csproj) { dotnet build $csproj.FullName --nologo -v q; if ($LASTEXITCODE) { throw 'dotnet build failed' } }
}
$argList = @('--headless', '--editor', '--path', $Project, '--language', 'en', '--quit-after', '3600', '--', '--check-scenes') + $Scenes
$outFile = [IO.Path]::GetTempFileName(); $errFile = [IO.Path]::GetTempFileName()
$quoted = $argList | ForEach-Object { '"' + $_ + '"' }
$p = Start-Process -FilePath $godot -ArgumentList $quoted -NoNewWindow -PassThru -RedirectStandardOutput $outFile -RedirectStandardError $errFile
if (-not $p.WaitForExit($TimeoutSeconds * 1000)) { $p.Kill(); Write-Host "TIMEOUT after $TimeoutSeconds s"; exit 2 }
$noise = 'Plugin is not attached to debugger|Unable to start the timer|RID allocations|ObjectDB instances|resources still in use|^\s+at: '
$lines = @(Get-Content $outFile) + @(Get-Content $errFile); Remove-Item $outFile, $errFile
$report = $lines | Where-Object { $_ -match '^(WARN|FAIL|RESULT) ' -or ($_ -match '^(ERROR|SCRIPT ERROR|WARNING):' -and $_ -notmatch $noise) }
$report | ForEach-Object { Write-Host $_ }
$bad = $report | Where-Object { $_ -match '^(WARN|FAIL|ERROR|SCRIPT ERROR) ' -or $_ -match '^(ERROR|SCRIPT ERROR):' }
if (-not ($lines -match '^RESULT ')) { Write-Host 'No RESULT line: the check did not run (plugin not enabled?)'; exit 2 }
if ($bad) { exit 1 } else { Write-Host 'OK: no warnings.'; exit 0 }
