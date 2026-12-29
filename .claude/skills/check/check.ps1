# Builds the solution, runs the unit tests, the browser tests and the tests of vs.ps1, and measures the time of each step.
# Prints the output of failed steps and a table at the end. Exit code: number of failed steps.

$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
Set-Location $root

# On Windows a running app locks its files, so that the build fails. Only the app of this repository is stopped.
# Elsewhere nothing is locked (and Get-NetTCPConnection does not exist), so a running app is left alone.
$appStopped = $false
$listener = $IsWindows ? (Get-NetTCPConnection -LocalPort 5096 -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1) : $null
if ($listener) {
    $app = Get-Process -Id $listener.OwningProcess -ErrorAction SilentlyContinue
    if ($app.Path -and $app.Path.StartsWith((Join-Path $root 'src'), [StringComparison]::OrdinalIgnoreCase)) {
        Stop-Process -Id $app.Id -Force
        $app.WaitForExit(10000) | Out-Null
        $appStopped = $true
    }
}

# Runs the given steps one after the other and returns the exit code, time and output of each.
function Invoke-Steps($steps) {
    $steps | ForEach-Object {
        $arguments = $_.Arguments
        $command = $_.Command ?? 'dotnet'
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $output = @(& $command @arguments 2>&1 | ForEach-Object { "$_" })
        [pscustomobject]@{ Name = $_.Name; Code = $LASTEXITCODE; Seconds = $watch.Elapsed.TotalSeconds; Output = $output }
    }
}

# A full rebuild, so that warnings of unchanged projects are shown too.
$build = @{ Name = 'Build'; Arguments = @('build', '--no-incremental') }
# Not at the same time: next to the unit tests the browser tests ran into their timeouts.
$tests = @(
    @{ Name = 'Unit tests'; Arguments = @('test', '--no-build') }
    @{ Name = 'Browser tests'; Arguments = @('run', '--project', 'tests/Ahnenbaum.BrowserTests', '--no-build') }
    @{ Name = 'Script tests'; Command = 'pwsh'; Arguments = @('-NoProfile', '-File', '.claude/skills/vs/vs.tests.ps1') }
)

$total = [Diagnostics.Stopwatch]::StartNew()
$runs = @(Invoke-Steps @($build))
$built = $runs.Count -eq 1 -and $runs[0].Code -eq 0
if ($built) {
    $runs += @(Invoke-Steps $tests)
}

$total.Stop()
$results = @()
foreach ($step in @($build) + $tests) {
    $run = $runs | Where-Object Name -eq $step.Name
    if (-not $run) {
        # Tests are skipped after a failed build; any other missing result is a failure.
        $skipped = -not $built -and $step.Name -ne 'Build'
        $results += [pscustomobject]@{ Step = $step.Name; Result = $skipped ? 'skipped' : 'FAILED'; Seconds = '-' }
        continue
    }

    $results += [pscustomobject]@{
        Step = $step.Name
        Result = $run.Code -eq 0 ? 'passed' : 'FAILED'
        Seconds = $run.Seconds.ToString('0.0', [cultureinfo]::InvariantCulture)
    }

    Write-Output "=== $($step.Name) (exit code $($run.Code))"
    if ($run.Code -eq 0) {
        # The last lines have the counts of warnings and tests.
        $run.Output | Where-Object { $_.Trim() } | Select-Object -Last 6
    }
    else {
        $run.Output
    }
}

$failed = @($results | Where-Object Result -eq 'FAILED').Count
$results += [pscustomobject]@{
    Step = 'Total'
    Result = $failed -eq 0 ? 'passed' : 'FAILED'
    Seconds = $total.Elapsed.TotalSeconds.ToString('0.0', [cultureinfo]::InvariantCulture)
}
$results | Format-Table -AutoSize | Out-String | Write-Output
Write-Output "App on port 5096 was stopped: $($appStopped ? 'yes' : 'no')"
exit $failed
