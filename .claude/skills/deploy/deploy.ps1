# Creates the standalone versions for Windows x64 and macOS arm64 in artifacts/deploy and tries out the one that fits this computer.
# With -Rid only the one for that system, e.g. -Rid osx-arm64; the last package for the other system is kept then.
# Exit code: number of failed steps.

param(
    [ValidateSet('win-x64', 'osx-arm64')]
    [string[]] $Rid = @('win-x64', 'osx-arm64')
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
Set-Location $root
$output = Join-Path $root 'artifacts/deploy'
$temp = Join-Path ([IO.Path]::GetTempPath()) "ahnenbaum-deploy-$PID"

# Packs a folder as .tar.gz. Windows has no executable permission, so the files that need it are named here.
function New-TarGz($folder, $archive, $executables) {
    $file = [IO.File]::Create($archive)
    $gzip = [IO.Compression.GZipStream]::new($file, [IO.Compression.CompressionLevel]::Optimal)
    $tar = [Formats.Tar.TarWriter]::new($gzip)
    try {
        $parent = Split-Path $folder
        foreach ($item in @(Get-Item $folder) + @(Get-ChildItem $folder -Recurse -Force)) {
            $name = [IO.Path]::GetRelativePath($parent, $item.FullName).Replace('\', '/')
            if ($item.PSIsContainer) {
                $entry = [Formats.Tar.PaxTarEntry]::new([Formats.Tar.TarEntryType]::Directory, "$name/")
                $entry.Mode = [IO.UnixFileMode]0x1ED # 755
                $tar.WriteEntry($entry)
                continue
            }

            $entry = [Formats.Tar.PaxTarEntry]::new([Formats.Tar.TarEntryType]::RegularFile, $name)
            $entry.Mode = $item.Name -in $executables ? [IO.UnixFileMode]0x1ED : [IO.UnixFileMode]0x1A4 # 755, 644
            $entry.ModificationTime = $item.LastWriteTimeUtc
            $entry.DataStream = [IO.File]::OpenRead($item.FullName)
            try { $tar.WriteEntry($entry) } finally { $entry.DataStream.Dispose() }
        }
    }
    finally {
        $tar.Dispose()
        $gzip.Dispose()
        $file.Dispose()
    }
}

# Unpacks the archive and starts the app in it with a temporary database and an invisible browser window; closing that must end the app.
function Test-Package($archive, $exe) {
    $folder = Join-Path $temp 'try'
    New-Item -ItemType Directory $folder | Out-Null
    if ($archive.EndsWith('.zip')) { Expand-Archive $archive $folder } else { tar -xzf $archive -C $folder }

    $log = Join-Path $temp 'app.log'
    $settings = Join-Path $temp 'desktop'
    # Started in another folder than its own, as macOS does.
    $process = Start-Process (Join-Path $folder $exe) -NoNewWindow -WorkingDirectory $temp -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err" -ArgumentList @(
        "`"--Database:Path=$(Join-Path $temp 'data/test.abdb')`"", "`"--Backup:OneDrivePath=$(Join-Path $temp 'onedrive')`"",
        "`"--Desktop:Folder=$settings`"", '--Desktop:BrowserArguments=--headless=new')
    try {
        $connected = $false
        foreach ($i in 1..60) {
            $connected = [bool](Select-String 'Window connected' $log -ErrorAction SilentlyContinue)
            if ($connected -or $process.HasExited) { break }
            Start-Sleep 1
        }

        if (-not $connected) {
            throw "No window connected to the app$($process.HasExited ? ", which ended with exit code $($process.ExitCode)" : '').`n$(Get-Content $log, "$log.err", "$settings/error.txt" -Raw -ErrorAction SilentlyContinue)"
        }

        # The styles, scripts and pictures the start page asks for; a missing one throws.
        $file = [IO.File]::Open("$settings/running.txt", 'Open', 'Read', 'ReadWrite')
        try { $url = [IO.StreamReader]::new($file).ReadToEnd() } finally { $file.Dispose() }
        $page = Invoke-WebRequest $url
        $files = @([regex]::Matches($page.Content, '(?:href|src)="([^"]+\.(?:css|js|png))"') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
        if ($files.Count -eq 0) { throw 'The start page has no styles or scripts.' }
        foreach ($name in $files) { Invoke-WebRequest ([Uri]::new([Uri]"$url/", $name)) | Out-Null }

        $browser = @(Get-Process msedge, chrome, 'Google Chrome', 'Microsoft Edge' -ErrorAction SilentlyContinue | Where-Object { $_.Parent.Id -eq $process.Id })
        if ($browser.Count -eq 0) { throw 'The browser of the app was not found.' }
        $browser | ForEach-Object { $_.Kill($true) }
        if (-not $process.WaitForExit(30000)) { throw 'The app still runs although its window is closed.' }
        Write-Output "Tried out: the window connects, $($files.Count) styles, scripts and pictures are served, and closing the window ends the app."
    }
    finally {
        if (-not $process.HasExited) {
            $process.Kill($true)
            $process.WaitForExit(10000) | Out-Null
        }
    }
}

# Folder: what is packed; App: where the program lies in it; Exe: what is started, as a path in the archive.
$targets = @(@(
    @{ Rid = 'win-x64'; Folder = 'Ahnenbaum'; App = 'Ahnenbaum'; Program = 'Ahnenbaum.Web.exe'; Exe = 'Ahnenbaum/Ahnenbaum.exe'; Extension = '.zip' }
    @{ Rid = 'osx-arm64'; Folder = 'Ahnenbaum.app'; App = 'Ahnenbaum.app/Contents/MacOS'; Program = 'Ahnenbaum.Web'; Exe = 'Ahnenbaum.app/Contents/MacOS/Ahnenbaum'; Extension = '.tar.gz' }
) | Where-Object Rid -in $Rid)
$architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture
$ownRid = $IsWindows -and $architecture -eq 'X64' ? 'win-x64' : $IsMacOS -and $architecture -eq 'Arm64' ? 'osx-arm64' : ''

if (git status --porcelain) {
    Write-Output 'Warning: there are uncommitted changes; they are in the packages, but the version number does not show it.'
}

# Only the last package for each system is kept.
if ($targets.Count -gt 1) { Remove-Item $output -Recurse -Force -ErrorAction Ignore }
else { Remove-Item (Join-Path $output "ahnenbaum-*-$($targets[0].Rid)$($targets[0].Extension)") -Force -ErrorAction Ignore }
New-Item -ItemType Directory $output, $temp -Force | Out-Null
$failed = 0
$watch = [Diagnostics.Stopwatch]::StartNew()
try {
    # One restore for all systems, as they share its result; after it they build in separate folders, so they can be published at the same time.
    $restore = @(& dotnet restore src/Ahnenbaum.Web "-p:RuntimeIdentifiers=`"$($targets.Rid -join ';')`"" -p:DesktopApp=true 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) { throw "Restore failed.`n$($restore -join "`n")" }
    $published = @($targets | ForEach-Object -Parallel {
        $app = Join-Path $using:temp "$($_.Rid)/$($_.App)"
        $log = @(& dotnet publish src/Ahnenbaum.Web -c Release -r $_.Rid -p:DesktopApp=true --no-restore -o $app 2>&1 | ForEach-Object { "$_" })
        [pscustomobject]@{ Rid = $_.Rid; Code = $LASTEXITCODE; Log = $log }
    })
    Write-Output ("Restored and published in {0:0} s" -f $watch.Elapsed.TotalSeconds)

    foreach ($target in $targets) {
        Write-Output "=== $($target.Rid)"
        try {
            $folder = Join-Path $temp "$($target.Rid)/$($target.Folder)"
            $app = Join-Path $temp "$($target.Rid)/$($target.App)"
            $publish = $published | Where-Object Rid -eq $target.Rid
            if ($publish.Code -ne 0) { throw ($publish.Log -join "`n") }
            $publish.Log | Where-Object { $_ -match 'warning' } | Select-Object -Unique
            # Read from the build folder, as the Windows package has everything in one file.
            $library = Get-Item "src/Ahnenbaum.Web/obj/Release/*/$($target.Rid)/Ahnenbaum.Web.dll" | Sort-Object LastWriteTime | Select-Object -Last 1
            $version = "$($library.VersionInfo.ProductVersion)".Split('+')[0]
            if (-not $version) { throw 'The version of the build was not found.' }
            # The program finds its parts under their own names, so it can be renamed.
            Move-Item (Join-Path $app $target.Program) (Join-Path $temp "$($target.Rid)/$($target.Exe)")
            if ($target.Rid -eq 'osx-arm64') {
                $contents = Split-Path $app
                [IO.File]::WriteAllText((Join-Path $contents 'Info.plist'), [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Info.plist')).Replace('$version', $version))
                New-Item -ItemType Directory (Join-Path $contents 'Resources') | Out-Null
                Copy-Item src/Ahnenbaum.Web/icon.icns (Join-Path $contents 'Resources')
            }
            $archive = Join-Path $output "ahnenbaum-$version-$($target.Rid)$($target.Extension)"
            if ($target.Extension -eq '.zip') { Compress-Archive $folder $archive }
            else { New-TarGz $folder $archive @('Ahnenbaum') }
            Write-Output ('{0} ({1:0} MB)' -f $archive, ((Get-Item $archive).Length / 1MB))

            if ($target.Rid -eq $ownRid) { Test-Package $archive $target.Exe }
            else { Write-Output 'Not tried out: made for another system.' }
        }
        catch {
            $failed++
            Write-Output "FAILED: $_"
        }
    }
}
catch {
    $failed++
    Write-Output "FAILED: $_"
}
finally {
    Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Output ("Failed steps: {0}, total time {1:0} s" -f $failed, $watch.Elapsed.TotalSeconds)
exit $failed
