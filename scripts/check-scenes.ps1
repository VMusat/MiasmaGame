<#
.SYNOPSIS
    Checks Godot scenes headless and reports the same node configuration warnings the editor shows
    (yellow triangles), plus scene load and parse errors. Exit code 1 on any problem.

.DESCRIPTION
    Opens the Godot editor headless with the addon game/addons/scene_check (enabled in project.godot),
    which opens each scene and reads the warnings from the scene dock. Without -Scenes it checks every
    .tscn except those in addons/ and tests/. Takes a few seconds.
    Avoid running it while the same project is open in the Godot editor: both write to game/.godot/.

.EXAMPLE
    .\scripts\check-scenes.ps1
    .\scripts\check-scenes.ps1 -Scenes res://scenes/Main.tscn -NoBuild
#>
param(
    [string[]]$Scenes = @(),
    [switch]$NoBuild,
    [int]$TimeoutSeconds = 180
)

. "$PSScriptRoot\_common.ps1"
$godot = Get-GodotPath

if (-not $NoBuild) {
    Write-Step "Building the game (the editor needs the C# assembly)"
    dotnet build (Join-Path $GameDir 'MiasmaGame.csproj') --nologo -v quiet
    Assert-ExitCode 'dotnet build'
}

Write-Step "Checking scenes"
$argList = @('--headless', '--editor', '--path', $GameDir, '--language', 'en', '--quit-after', '3600', '--', '--check-scenes') + $Scenes
$quoted = $argList | ForEach-Object { '"' + $_ + '"' }
$outFile = [IO.Path]::GetTempFileName()
$errFile = [IO.Path]::GetTempFileName()
try {
    $process = Start-Process -FilePath $godot -ArgumentList $quoted -NoNewWindow -PassThru `
        -RedirectStandardOutput $outFile -RedirectStandardError $errFile
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        $process.Kill()
        Write-Host "TIMEOUT after $TimeoutSeconds s" -ForegroundColor Red
        exit 2
    }
    $lines = @(Get-Content $outFile) + @(Get-Content $errFile)
}
finally {
    Remove-Item $outFile, $errFile -ErrorAction SilentlyContinue
}

# Known harmless messages of a headless editor run.
$noise = 'Plugin is not attached to debugger|Unable to start the timer|RID allocations|ObjectDB instances|resources still in use|^\s+at: '
$report = $lines | Where-Object { $_ -match '^(WARN|FAIL|RESULT|PIECES) ' -or ($_ -match '^(ERROR|SCRIPT ERROR|WARNING):' -and $_ -notmatch $noise) }
$report | ForEach-Object { Write-Host $_ }

if (-not ($lines -match '^RESULT ')) {
    Write-Host 'No RESULT line: the check did not run (is the scene_check plugin enabled in project.godot?)' -ForegroundColor Red
    exit 2
}
$bad = $report | Where-Object { $_ -match '^(WARN|FAIL) ' -or $_ -match '^(ERROR|SCRIPT ERROR):' }
if ($bad) {
    Write-Host 'Scene check found problems.' -ForegroundColor Red
    exit 1
}
Write-Host 'OK: no scene warnings.' -ForegroundColor Green
