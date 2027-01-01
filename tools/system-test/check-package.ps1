<#
.SYNOPSIS
Checks a built package: its checksum, its contents, and that it starts.

.DESCRIPTION
Covers IN-01, and IN-02 as far as a program can, of the system integration test document
(docs/<lang>/testing/). Extracts the ZIP to a temporary folder and starts the application twice without a
window, on a copy of tests/system/seed: the user's data, camera, microphone, and speakers are not used.
Compares its version with the ZIP's name, and fails on any error in its logs.

A package from before the option --app-data would open the user's own data, so such a package is refused
before it is started.

.PARAMETER Zip
The package; build/release/VirtualVesselStudio-v*-win-x64.zip by default. SHA256SUMS.txt is next to it.

.EXAMPLE
pwsh tools/system-test/check-package.ps1
#>
param([string] $Zip)

$ErrorActionPreference = 'Stop'
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$startSeconds = 120
if (-not $Zip)
{
    $found = @(Get-ChildItem (Join-Path $repository 'build\release') -Filter 'VirtualVesselStudio-v*-win-x64.zip' -ErrorAction SilentlyContinue)
    if ($found.Count -ne 1) { throw "build/release holds $($found.Count) packages; name one with -Zip." }
    $Zip = $found[0].FullName
}

$Zip = (Resolve-Path $Zip).Path
$name = Split-Path $Zip -Leaf
if ($name -notmatch '^VirtualVesselStudio-v(\d+\.\d+\.\d+)-win-x64\.zip$') { throw "$name does not have the name of a package." }
$version = $Matches[1]

# IN-01: the checksum, and the contents.
$hash = (Get-FileHash -Algorithm SHA256 $Zip).Hash.ToLowerInvariant()
$sums = Get-Content (Join-Path (Split-Path $Zip) 'SHA256SUMS.txt')
if ($sums -notcontains "$hash  $name") { throw "SHA256SUMS.txt does not have $hash for $name." }
"OK  SHA-256 $hash"

$folder = Join-Path ([System.IO.Path]::GetTempPath()) "VirtualVesselPackage-$([guid]::NewGuid().ToString('N'))"
$process = $null
try
{
    Expand-Archive -Path $Zip -DestinationPath $folder
    $package = Join-Path $folder 'VirtualVesselStudio'
    foreach ($file in 'VirtualVesselStudio.exe', 'VirtualVesselStudio.Updater.exe', 'LICENSE', 'NOTICE', 'TRADEMARKS.md', 'Samples\otoha-chan.vrm')
    {
        if (-not (Test-Path (Join-Path $package $file))) { throw "The package has no $file." }
    }

    "OK  Extracted, $((Get-ChildItem $package -Recurse -File).Count) files"

    # The option is a string of the program: UTF-16 in an assembly, UTF-8 in IL2CPP's metadata.
    $code = @(Get-ChildItem (Join-Path $package 'VirtualVesselStudio_Data') -Recurse -File -Include 'VirtualVessel.Application.dll', 'global-metadata.dat')
    $knows = $code | Where-Object {
        $bytes = [System.IO.File]::ReadAllBytes($_.FullName)
        [System.Text.Encoding]::Latin1.GetString($bytes).Contains('--app-data') -or [System.Text.Encoding]::Latin1.GetString($bytes).Contains("-`0-`0a`0p`0p`0-`0d`0a`0t`0a")
    }
    if (-not $knows) { throw 'This package does not know --app-data and would open your own data. It was not started.' }

    # IN-02: it starts, twice, as the second start reads what the first wrote.
    $appData = Join-Path $folder 'AppData'
    Copy-Item -Recurse (Join-Path $repository 'tests\system\seed') $appData
    $logs = Join-Path $appData 'VirtualVesselStudio\Data\Logs\Application'
    foreach ($start in 1, 2)
    {
        $before = @(Get-ChildItem $logs -Filter '*.jsonl' -ErrorAction SilentlyContinue).Name
        $process = Start-Process (Join-Path $package 'VirtualVesselStudio.exe') -PassThru -ArgumentList @('-batchmode', '--app-data', "`"$appData`"", '-logFile', "`"$(Join-Path $folder "player-$start.log")`"")
        $deadline = (Get-Date).AddSeconds($startSeconds)
        do
        {
            Start-Sleep -Milliseconds 500
            $log = Get-ChildItem $logs -Filter '*.jsonl' -ErrorAction SilentlyContinue | Where-Object { $_.Name -notin $before } | Select-Object -First 1
            $text = if ($log) { [System.IO.StreamReader]::new([System.IO.File]::Open($log.FullName, 'Open', 'Read', 'ReadWrite')).ReadToEnd() } else { '' }
            if ($process.HasExited) { throw "Start $start ended by itself (exit code $($process.ExitCode))." }
            if ((Get-Date) -gt $deadline) { throw "Start $start was not ready after $startSeconds s." }
        } until ($text -match 'Application started in')

        # A little longer, for what starts after that.
        Start-Sleep -Seconds 5
        $text = [System.IO.StreamReader]::new([System.IO.File]::Open($log.FullName, 'Open', 'Read', 'ReadWrite')).ReadToEnd()
        $process.Kill()
        $process.WaitForExit()

        # The last line may be half written.
        $entries = $text -split "`n" | Where-Object { $_.TrimEnd().EndsWith('}') } | ForEach-Object { $_ | ConvertFrom-Json }
        $problems = @($entries | Where-Object { $_.lvl -in 'Error', 'Critical', 'Fatal' })
        if ($problems.Count -gt 0) { throw "Start $start logged $($problems.Count) error(s): $($problems[0].msg)" }
        $started = ($entries | Where-Object { $_.msg -match 'Application started in' } | Select-Object -First 1).msg
        if ($started -notmatch ' 0 unavailable') { throw "Start ${start}: $started" }
        $header = $entries | Where-Object { $_.header } | Select-Object -First 1
        $build = $header.buildIdentifier
        if ($header.applicationVersion -ne $version -or -not "$build".StartsWith("v$version+")) { throw "The application is not version ${version}: $($header.applicationVersion), $build." }
        "OK  Start ${start}: $build $started"
    }
}
finally
{
    if ($process -and -not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
    Remove-Item -Recurse -Force $folder -ErrorAction SilentlyContinue
}

'The package is OK. Look at the window and try the first steps by hand (IN-02 to IN-04).'
