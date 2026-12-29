# Opens the repository in VS Code, optionally with a file: a path or (part of) a file name, also with ":line" or ":line:column".
# Exit code: 0 = opened, 1 = nothing found or no VS Code, 2 = several files fit (they are listed, nothing is opened).
# -DryRun only shows what would be opened.
param([string]$Item = '', [switch]$DryRun)

$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path

$null = $Item.Trim() -match '^(?<name>.*?)(?<place>(:\d+){0,2})$'
$name, $place = $Matches.name, $Matches.place

$file = $null
if ($name) {
    $path = [IO.Path]::IsPathRooted($name) ? $name : (Join-Path $root $name)
    if (Test-Path -LiteralPath $path -PathType Leaf) {
        $file = (Resolve-Path -LiteralPath $path).Path
    }
    else {
        # Also new files, but nothing ignored such as bin and obj. The best kind of match counts: whole name, name without extension, part of the path.
        $files = @(git -C $root -c core.quotePath=false ls-files --cached --others --exclude-standard | Where-Object { Test-Path -LiteralPath (Join-Path $root $_) } | Sort-Object -Unique)
        $wanted = $name.Replace('\', '/')
        $found = @($files | Where-Object { [IO.Path]::GetFileName($_) -eq $wanted })
        if (!$found) { $found = @($files | Where-Object { [IO.Path]::GetFileNameWithoutExtension($_) -eq $wanted }) }
        if (!$found) { $found = @($files | Where-Object { $_.Contains($wanted, [StringComparison]::OrdinalIgnoreCase) }) }
        if (!$found) {
            "Nothing found: $name"
            exit 1
        }
        if ($found.Count -gt 1) {
            "Several files fit:"
            $found | Select-Object -First 30
            if ($found.Count -gt 30) { "… and $($found.Count - 30) more" }
            exit 2
        }
        $file = Join-Path $root $found[0]
    }
}

$code = @(
    (Get-Command code -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    '/Applications/Visual Studio Code.app/Contents/Resources/app/bin/code'
    $env:LOCALAPPDATA ? "$env:LOCALAPPDATA\Programs\Microsoft VS Code\bin\code.cmd" : $null
) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
if (!$code) {
    'VS Code was not found.'
    exit 1
}

# Always with the folder: VS Code knows its windows by their folder, so it uses the one of this project again, or opens it.
$arguments = $file ? @($root, '--goto', "$file$place") : @($root)
if (!$DryRun) {
    & $code @arguments
    if ($LASTEXITCODE) { exit 1 }
}
"$($DryRun ? 'Would open' : 'Opened'): $($file ? "$([IO.Path]::GetRelativePath($root, $file))$place" : $root)"
exit 0
