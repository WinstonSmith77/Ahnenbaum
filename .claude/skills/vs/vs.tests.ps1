# Tests vs.ps1 with a stand-in for "code" that only writes down its arguments, so that no window opens.
# Exit code: number of failed checks.

$script = Join-Path $PSScriptRoot 'vs.ps1'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$folder = Join-Path ([IO.Path]::GetTempPath()) "ahnenbaum vs $([guid]::NewGuid())"
$written = Join-Path $folder 'arguments.txt'
$failures = 0

# A folder with a space in its name, like the one VS Code is installed in.
$bin = (New-Item -ItemType Directory -Path (Join-Path $folder 'Programs/Microsoft VS Code/bin') -Force).FullName
$fake = Join-Path $bin ($IsWindows ? 'code.cmd' : 'code')
if ($IsWindows) {
    Set-Content -LiteralPath $fake -Value @('@echo off', ':next', 'if "%~1"=="" exit /b %FAKE_EXIT%', '>>"%FAKE_WRITTEN%" echo(%~1', 'shift', 'goto next')
}
else {
    Set-Content -LiteralPath $fake -Value @('#!/bin/sh', 'printf "%s\n" "$@" >> "$FAKE_WRITTEN"', 'exit $FAKE_EXIT')
    chmod +x $fake
}

function Test-Vs([string]$what, [string[]]$arguments, [int]$code, [string[]]$passed, [string]$says = '') {
    Remove-Item -LiteralPath $written -ErrorAction SilentlyContinue
    $output = @(& pwsh -NoProfile -File $script @arguments 2>&1 | ForEach-Object { "$_" }) -join "`n"
    $exit = $LASTEXITCODE
    $actual = (Test-Path -LiteralPath $written) ? @(Get-Content -LiteralPath $written) : @()
    $ok = $exit -eq $code -and ($actual -join "`n") -eq ($passed -join "`n") -and $output.Contains($says)
    if (!$ok) { $script:failures++ }
    "$($ok ? 'PASS' : 'FAIL')  $what$($ok ? '' : "`n      exit code $exit, passed: $($actual -join ' | ')`n      $output")"
}

$before = $env:PATH, $env:LOCALAPPDATA
try {
    $env:PATH = $bin + [IO.Path]::PathSeparator + $env:PATH
    $env:FAKE_WRITTEN = $written
    $env:FAKE_EXIT = '0'
    $readme = Join-Path $root 'README.md'
    $service = Join-Path $root 'src/Ahnenbaum.Web/Services/PersonService.cs'

    Test-Vs 'without an item only the folder is opened' @() 0 @($root)
    Test-Vs 'a file by its name' @('README.md') 0 @($root, '--goto', $readme) 'Opened: README.md'
    Test-Vs 'a file by its full path, with line and column' @("${readme}:3:2") 0 @($root, '--goto', "${readme}:3:2")
    Test-Vs 'a file somewhere below, by its name without extension in lower case, with a line' @('personservice:12') 0 @($root, '--goto', "${service}:12")
    Test-Vs 'part of a path' @('services/personservice.cs') 0 @($root, '--goto', $service)
    Test-Vs 'part of a path with backslashes' @('services\personservice.cs') 0 @($root, '--goto', $service)
    Test-Vs 'several files that fit are listed, and nothing is opened' @('SKILL.md') 2 @() '.claude/skills/vs/SKILL.md'
    Test-Vs 'without a match nothing is opened' @('no such file') 1 @() 'Nothing found: no such file'
    Test-Vs 'a dry run opens nothing' @('README.md', '-DryRun') 0 @() 'Would open: README.md'
    $env:FAKE_EXIT = '3'
    Test-Vs 'a failure of VS Code is passed on' @() 1 @($root)
    $env:FAKE_EXIT = '0'

    if ($IsWindows) {
        # Elsewhere this would find the real VS Code.
        $env:LOCALAPPDATA = $folder
        $env:PATH = ($before[0].Split([IO.Path]::PathSeparator) | Where-Object { $_ -and !(Test-Path -LiteralPath (Join-Path $_ 'code.cmd')) }) -join [IO.Path]::PathSeparator
        Test-Vs 'VS Code is found where Windows installs it, also if it is not in the path' @() 0 @($root)
    }
}
finally {
    $env:PATH, $env:LOCALAPPDATA = $before
    Remove-Item -LiteralPath $folder -Recurse -Force
}

$failures ? "$failures checks failed." : 'All checks passed.'
exit $failures
