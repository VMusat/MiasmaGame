<#
 Records scripted routes of the mobility spike with Godot's Movie Maker (needs a window) and keeps a few PNGs
 per route in captures/<route>/. Usage: ./capture.ps1 [-Routes step40,ledge130] [-Fps 30] [-Keep 6]
#>
param(
    [string[]]$Routes = @('step40', 'step50', 'steps', 'stairs-up', 'stairs-down', 'ledge130', 'ledge150-jump', 'ledge180', 'ledge200', 'lowceiling', 'slopes', 'vcorner', 'facing'),
    [int]$Fps = 30,
    [int]$Keep = 6
)
$ErrorActionPreference = "Stop"
$godot = $env:GODOT
if (-not $godot) { $godot = [Environment]::GetEnvironmentVariable("GODOT", "User") }

Push-Location $PSScriptRoot
try {
    dotnet build --nologo -v q
    if ($LASTEXITCODE -ne 0) { exit 1 }
    foreach ($route in $Routes) {
        $tmp = Join-Path $env:TEMP "mobility-spike-capture\$route"
        if (Test-Path $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
        New-Item -ItemType Directory -Force $tmp | Out-Null
        & $godot --path . res://Demo/Showcase.tscn --resolution 960x540 --write-movie (Join-Path $tmp 'frame.png') `
            --fixed-fps $Fps --quit-after 400 -- "--route=$route" 2>&1 | Where-Object { $_ -match 'ERROR|WARNING|Unknown' }
        $out = Join-Path $PSScriptRoot "captures\$route"
        if (Test-Path $out) { Remove-Item -LiteralPath $out -Recurse -Force }
        New-Item -ItemType Directory -Force $out | Out-Null
        $all = @(Get-ChildItem -LiteralPath $tmp -Filter 'frame*.png' | Sort-Object Name)
        for ($i = 0; $i -lt $all.Count; $i++) {
            if (($i % $Keep) -eq 0 -or $i -eq $all.Count - 1) { Copy-Item $all[$i].FullName $out }
        }
        Remove-Item -LiteralPath $tmp -Recurse -Force
        Write-Host "$route : kept $(@(Get-ChildItem $out).Count) of $($all.Count) frames"
    }
} finally { Pop-Location }
