<#
.SYNOPSIS
    Runs every automated test without a screen: the simulation core (xUnit) and the Godot
    integration tests (GdUnit4Net, headless Godot).

.DESCRIPTION
    1. Imports the Godot project headless if it has never been imported (fresh clone).
    2. Builds once, then runs the tests in parts side by side: the two core projects and three Godots, each with some
       of the integration suites (the last one takes every suite the others do not name, so a new suite is never left
       out). With arguments of its own it is a single `dotnet test`. Everything is under a watchdog: if it has not
       finished after -TimeoutMinutes, it is stopped (with the Godot and test-host processes it started) and the run FAILS.
       A hang is a failure, never "still running" (risk T8: a failing Godot test can hang the whole run).
    3. Prints only a summary: per-project counts and each failing test with its message. The full output
       is kept in the log file (-Log) for when the summary is not enough.
    4. On full runs (no extra arguments, no -Quick), checks every scene for editor warnings.
    Extra arguments are passed to `dotnet test`. Exits with a non-zero code if anything fails.

    -Quick leaves out the tests that simulate minutes of miasma (category Slow) and the scene check: for
    iterating. Before every commit, run it without -Quick.

.EXAMPLE
    .\scripts\test.ps1
    .\scripts\test.ps1 -Quick
    .\scripts\test.ps1 --filter "FullyQualifiedName~ConcentrationTests"
    .\scripts\test.ps1 --filter "Category=Performance" -TimeoutMinutes 5
#>
# No positional binding: otherwise '--filter' would land in -Log instead of being passed to dotnet test.
[CmdletBinding(PositionalBinding = $false)]
param(
    [switch]$Quick,
    [double]$TimeoutMinutes = 5,
    [string]$Log = (Join-Path ([IO.Path]::GetTempPath()) 'miasma-tests.log'),
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$Rest = @()
)

. "$PSScriptRoot\_common.ps1"

$godot = Get-GodotPath
# GdUnit4Net finds Godot through GODOT_BIN.
if (-not $env:GODOT_BIN) { $env:GODOT_BIN = $godot }

if (-not (Test-Path (Join-Path $GameDir '.godot\imported'))) {
    Write-Step "Importing the Godot project (first run)"
    & $godot --headless --path $GameDir --import 2>&1 | Out-Null
    Assert-ExitCode 'Godot import'
}

$testArgs = @($Rest)
if ($Quick) {
    $i = [Array]::IndexOf($testArgs, '--filter')
    if ($i -ge 0 -and $i + 1 -lt $testArgs.Count) { $testArgs[$i + 1] = "($($testArgs[$i + 1]))&Category!=Slow" }
    else { $testArgs += @('--filter', 'Category!=Slow') }
    Write-Step "Running the quick tests (without the Slow category; run the full suite before committing)"
}
else {
    Write-Step "Running all tests (core + Godot integration, headless)"
}
# Normal verbosity names every test, so a failure is always attributed to one.
$testArgs += @('--logger', 'console;verbosity=normal')

$started = Get-Date
# Each part: what it runs and which tests. Suites that take about as long go together.
$parts = @(if ($Rest.Count -gt 0) { , @{ Name = 'all'; Target = $SolutionPath; Arguments = $testArgs } }
else {
    $gameProject = Join-Path $GameDir 'MiasmaGame.csproj'
    $groups = @(
        @{ Name = 'godot-movement'; Suites = @('MiasmaGame.Tests.CameraTests', 'MiasmaGame.Tests.Mobility', 'MiasmaGame.Tests.WorldTests', 'MiasmaGame.Tests.CharactersTests') },
        @{ Name = 'godot-companions'; Suites = @('MiasmaGame.Tests.CompanionsTests') }
    )
    function New-Part($name, $target, $filter) {
        if ($Quick) { $filter = if ($filter) { "($filter)&Category!=Slow" } else { 'Category!=Slow' } }
        $arguments = @('--no-build', '--logger', 'console;verbosity=normal')
        if ($filter) { $arguments += @('--filter', $filter) }
        @{ Name = $name; Target = $target; Arguments = $arguments }
    }
    New-Part 'core-simulation' (Join-Path $RepoRoot 'tests\MiasmaGame.Simulation.Tests\MiasmaGame.Simulation.Tests.csproj') ''
    New-Part 'core-world' (Join-Path $RepoRoot 'tests\MiasmaGame.World.Tests\MiasmaGame.World.Tests.csproj') ''
    foreach ($g in $groups) { New-Part $g.Name $gameProject (($g.Suites | ForEach-Object { "FullyQualifiedName~$_." }) -join '|') }
    New-Part 'godot-rest' $gameProject (($groups.Suites | ForEach-Object { "FullyQualifiedName!~$_." }) -join '&')
})
Set-Content -Path $Log -Value '' -Encoding utf8
$built = $true
if ($parts.Count -gt 1) {
    # Once, so that the parts do not write the same files.
    dotnet build $SolutionPath --nologo -v quiet *> $Log
    $built = $LASTEXITCODE -eq 0
}
$jobs = @(if ($built) {
    foreach ($part in $parts) {
        $part.Log = "$Log.$($part.Name)"
        Set-Content -Path $part.Log -Value '' -Encoding utf8
        Start-Job -ArgumentList $part.Target, $part.Arguments, $part.Log {
            param($target, $arguments, $log)
            dotnet test $target --nologo @arguments *> $log
            $LASTEXITCODE
        }
    }
})
# When Godot itself crashes, GdUnit4Net goes on waiting for it until its own time limit (3 min): look for the crash in
# the logs every few seconds and stop at once (risk T8).
$crashed = $false
$deadline = $started.AddMinutes($TimeoutMinutes)
do {
    if ($jobs) { Wait-Job $jobs -Timeout 2 | Out-Null }
    $finished = -not ($jobs | Where-Object { $_.State -eq 'Running' })
    if (-not $finished) {
        $crashed = [bool](Select-String -Path $parts.Log -Pattern 'Godot /err: (Fatal error\.|ERROR: FATAL:|CrashHandlerException)' -Quiet -ErrorAction SilentlyContinue)
    }
} until ($finished -or $crashed -or (Get-Date) -ge $deadline)
$timedOut = -not $finished
if ($timedOut) {
    # Stop only what this run started: Godot instances and test hosts launched after it began.
    Get-Process | Where-Object { $_.ProcessName -match '^(Godot|testhost)' -and $_.StartTime -ge $started } |
        Stop-Process -Force -ErrorAction SilentlyContinue
    Wait-Job $jobs -Timeout 60 | Out-Null
}
$exitCode = if ($timedOut -or -not $built) { 1 } else { ($jobs | ForEach-Object { [Math]::Abs([int](Receive-Job $_ | Select-Object -Last 1)) } | Measure-Object -Maximum).Maximum }
if ($jobs) { Remove-Job $jobs -Force }
if ($built) {
    # One log to read, with every part.
    $parts | ForEach-Object { "==== $($_.Name)"; Get-Content $_.Log } | Out-File $Log -Encoding utf8
    Remove-Item $parts.Log -ErrorAction SilentlyContinue
}
$minutes = ((Get-Date) - $started).TotalMinutes

# Summary: counts per project, failing tests with their message, compile errors, and the last test that started
# when it hung.
$lines = if (Test-Path $Log) { Get-Content $Log } else { @() }
# Each test project ends with a block: "Pruebas totales: N / Correcto: N / Con error: N / Omitido: N" (or English).
$summary = @(for ($k = 0; $k -lt $lines.Count; $k++) {
    if ($lines[$k] -match '^\s*(Pruebas totales|Total tests):\s*(\d+)') {
        $total = $Matches[2]; $passed = 0; $failed = 0; $skipped = 0
        for ($m = $k + 1; $m -lt [Math]::Min($k + 5, $lines.Count); $m++) {
            if ($lines[$m] -match '^\s*(Correcto|Passed):\s*(\d+)') { $passed = $Matches[2] }
            elseif ($lines[$m] -match '^\s*(Con error|Incorrecto|Failed):\s*(\d+)') { $failed = $Matches[2] }
            elseif ($lines[$m] -match '^\s*(Omitido|Skipped):\s*(\d+)') { $skipped = $Matches[2] }
        }
        "$total tests: $passed passed, $failed failed, $skipped skipped"
    }
})
$failures = for ($k = 0; $k -lt $lines.Count; $k++) {
    if ($lines[$k] -match '^\s+(Con error|Failed) (\S+)') {
        $message = ''
        for ($m = $k + 1; $m -lt [Math]::Min($k + 6, $lines.Count); $m++) {
            if ($lines[$m] -match '(Mensaje de error|Error Message):') { $message = $lines[$m + 1].Trim(); break }
        }
        "  FAILED $($Matches[2])$(if ($message) { ": $message" })"
    }
}
$compileErrors = $lines | Select-String -Pattern 'error CS\d+' | ForEach-Object { '  ' + ($_.Line -replace '\s*\[.*$', '').Trim() } | Select-Object -Unique -First 10

Write-Host ""
$summary | ForEach-Object { Write-Host "  $_" }
# A part that ran nothing is not a pass.
$silent = $built -and -not $timedOut -and $summary.Count -lt $parts.Count -and $parts.Count -gt 1
if ($silent) { Write-Host "  FAILED: only $($summary.Count) of $($parts.Count) parts reported results" -ForegroundColor Red }
$failures | Select-Object -Unique | ForEach-Object { Write-Host $_ -ForegroundColor Red }
$compileErrors | ForEach-Object { Write-Host $_ -ForegroundColor Red }
Write-Host ("  Time: {0:0.0} min. Full output: {1}" -f $minutes, $Log)

if ($timedOut) {
    $last = $lines | Select-String -Pattern '^\s+(Correctas|Con error|Passed|Failed) (\S+)' | Select-Object -Last 1
    Write-Host ""
    if ($crashed) {
        # Crashes are rare: keep the evidence, the next run writes over the log.
        $evidence = Join-Path ([IO.Path]::GetTempPath()) ("miasma-crash-{0:yyyyMMdd-HHmmss}.log" -f (Get-Date))
        Copy-Item $Log $evidence
        Write-Host "GODOT CRASHED: stopped and counted as a failure. Look for 'Fatal error' in $evidence" -ForegroundColor Red
    }
    else { Write-Host "TIMED OUT after $TimeoutMinutes min: stopped and counted as a failure." -ForegroundColor Red }
    if ($last) { Write-Host "  Last test that finished: $($last.Matches[0].Groups[2].Value)" -ForegroundColor Red }
    Write-Host "  See risk T8 and docs/tech/gdunit4net.md. To narrow it down, run the Godot suites one by one with --filter." -ForegroundColor Red
    exit 1
}
if ($exitCode -ne 0 -or $silent -or $failures -or $compileErrors) {
    Write-Host ""
    Write-Host "Tests failed." -ForegroundColor Red
    exit 1
}

# Scene warnings only on full runs (a filter or -Quick means a targeted run).
if ($Rest.Count -eq 0 -and -not $Quick) {
    $global:LASTEXITCODE = 0 # dotnet ran in a job: start the scene check from a clean exit code
    & "$PSScriptRoot\check-scenes.ps1" -NoBuild
    Assert-ExitCode 'scene check'
}

Write-Host ""
Write-Host "All tests passed." -ForegroundColor Green
