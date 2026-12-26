# Creates the standalone versions for Windows x64 and macOS arm64 in artifacts/deploy and tries out the one that fits this computer.
# Exit code: number of failed steps.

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

# Unpacks the archive and starts the app in it with a temporary database.
function Test-Package($archive, $exe) {
    $folder = Join-Path $temp 'try'
    New-Item -ItemType Directory $folder | Out-Null
    if ($archive.EndsWith('.zip')) { Expand-Archive $archive $folder } else { tar -xzf $archive -C $folder }
    $app = Join-Path (Get-ChildItem $folder -Directory | Select-Object -First 1).FullName 'app'

    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $url = "http://localhost:$($listener.LocalEndpoint.Port)"
    $listener.Stop()

    $log = Join-Path $temp 'app.log'
    # Without -NoNewWindow Windows opens a console window, and closing that ends the app.
    $process = Start-Process (Join-Path $app $exe) -NoNewWindow -WorkingDirectory $app -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err" -ArgumentList @(
        '--urls', $url, '--environment', 'Production',
        "`"--Database:Path=$(Join-Path $temp 'data/test.abdb')`"", "`"--Backup:OneDrivePath=$(Join-Path $temp 'onedrive')`"")
    try {
        $page = $null
        foreach ($i in 1..60) {
            try { $page = Invoke-WebRequest $url; break }
            catch {
                if ($process.HasExited) { break }
                Start-Sleep 1
            }
        }

        if (-not $page) {
            throw "The app did not answer$($process.HasExited ? " and ended with exit code $($process.ExitCode)" : '').`n$(Get-Content $log, "$log.err" -Raw)"
        }

        # The styles and scripts the start page asks for; a missing one throws.
        $files = @([regex]::Matches($page.Content, '(?:href|src)="([^"]+\.(?:css|js))"') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
        if ($files.Count -eq 0) { throw 'The start page has no styles or scripts.' }
        foreach ($name in $files) { Invoke-WebRequest ([Uri]::new([Uri]"$url/", $name)) | Out-Null }
        Write-Output "Tried out: start page and $($files.Count) styles and scripts are served."
    }
    finally {
        if (-not $process.HasExited) {
            $process.Kill($true)
            $process.WaitForExit(10000) | Out-Null
        }
    }
}

$targets = @(
    @{ Rid = 'win-x64'; Exe = 'Ahnenbaum.Web.exe'; Start = 'start.cmd'; Extension = '.zip' }
    @{ Rid = 'osx-arm64'; Exe = 'Ahnenbaum.Web'; Start = 'start.command'; Extension = '.tar.gz' }
)
$architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture
$ownRid = $IsWindows -and $architecture -eq 'X64' ? 'win-x64' : $IsMacOS -and $architecture -eq 'Arm64' ? 'osx-arm64' : ''

if (git status --porcelain) {
    Write-Output 'Warning: there are uncommitted changes; they are in the packages, but the version number does not show it.'
}

# Only the last packages are kept.
if (Test-Path $output) { Remove-Item $output -Recurse -Force }
New-Item -ItemType Directory $output, $temp | Out-Null
$failed = 0
$watch = [Diagnostics.Stopwatch]::StartNew()
try {
    # One restore for both systems, as they share its result; after it they build in separate folders, so both can be published at the same time.
    $restore = @(& dotnet restore src/Ahnenbaum.Web "-p:RuntimeIdentifiers=`"$($targets.Rid -join ';')`"" -p:SelfContained=true 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) { throw "Restore failed.`n$($restore -join "`n")" }
    $published = @($targets | ForEach-Object -Parallel {
        $app = Join-Path $using:temp "$($_.Rid)/Ahnenbaum/app"
        $log = @(& dotnet publish src/Ahnenbaum.Web -c Release -r $_.Rid --self-contained --no-restore -o $app 2>&1 | ForEach-Object { "$_" })
        [pscustomobject]@{ Rid = $_.Rid; Code = $LASTEXITCODE; Log = $log }
    })
    Write-Output ("Restored and published in {0:0} s" -f $watch.Elapsed.TotalSeconds)

    foreach ($target in $targets) {
        Write-Output "=== $($target.Rid)"
        try {
            $folder = Join-Path $temp "$($target.Rid)/Ahnenbaum"
            $app = Join-Path $folder 'app'
            $publish = $published | Where-Object Rid -eq $target.Rid
            if ($publish.Code -ne 0) { throw ($publish.Log -join "`n") }
            $publish.Log | Where-Object { $_ -match 'warning' } | Select-Object -Unique
            Copy-Item (Join-Path $PSScriptRoot $target.Start) $folder

            $version = (Get-Item (Join-Path $app 'Ahnenbaum.Web.dll')).VersionInfo.ProductVersion.Split('+')[0]
            $archive = Join-Path $output "ahnenbaum-$version-$($target.Rid)$($target.Extension)"
            if ($target.Extension -eq '.zip') { Compress-Archive $folder $archive }
            else { New-TarGz $folder $archive @($target.Exe, $target.Start) }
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
