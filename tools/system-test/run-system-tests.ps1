<#
.SYNOPSIS
Runs the automated system tests and writes their record.

.DESCRIPTION
Runs the whole application in the Unity Editor on separate data, without the PC's camera, microphone,
or speakers, and streaming only to this PC (system integration test document, docs/<lang>/testing/).
Needs ffmpeg and ffprobe on the PATH. Writes build/system-test/record.md: the result of each item of the
document that a test covers, ready to be copied into it. An item that several tests cover is OK only when
all of them pass, and an item of the long run only when it lasted the 240 minutes the document asks for.

The tests run on a mirrored copy of the working tree, so the Unity Editor can stay open.

.PARAMETER SoakMinutes
How long the long run (PF) lasts; 2 minutes by default.

.PARAMETER Filter
Runs only tests whose full name matches; all system tests by default.

.PARAMETER CopyRoot
Where the working tree is mirrored to; see tools/unity/run-tests.ps1.

.EXAMPLE
pwsh tools/system-test/run-system-tests.ps1
pwsh tools/system-test/run-system-tests.ps1 -SoakMinutes 240 -Filter VirtualVessel.Application.SystemTests.LongRunTests
#>
param(
    [double] $SoakMinutes = 2,
    [string] $Filter = 'VirtualVessel.Application.SystemTests',
    [string] $CopyRoot
)

$ErrorActionPreference = 'Stop'
$fullSoakMinutes = 240
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$output = Join-Path $repository 'build\system-test'
New-Item -ItemType Directory -Force $output | Out-Null
$results = Join-Path $output 'results.xml'
$record = Join-Path $output 'record.md'
Remove-Item $results, $record -ErrorAction SilentlyContinue

$env:VV_SOAK_MINUTES = $SoakMinutes.ToString([cultureinfo]::InvariantCulture)
$env:VV_SOAK_REPORT = Join-Path $output 'long-run.csv'
$arguments = @('-NoProfile', '-File', (Join-Path $repository 'tools\unity\run-tests.ps1'), '-Platform', 'PlayMode', '-Copy', '-Filter', $Filter, '-Output', $output)
if ($CopyRoot) { $arguments += @('-CopyRoot', $CopyRoot) }
& pwsh @arguments
$failed = $LASTEXITCODE -ne 0
if (-not (Test-Path $results)) { throw "There are no results; see $output\log.txt." }

[xml] $xml = Get-Content $results
$covered = foreach ($case in $xml.SelectNodes('//test-case'))
{
    foreach ($property in $case.SelectNodes('properties/property[@name="Item"]'))
    {
        [pscustomobject]@{ Item = $property.value; Test = $case.name; Result = $case.result }
    }
}

$commit = (git -C $repository rev-parse --short=9 HEAD).Trim()
if (git -C $repository status --porcelain) { $commit += ' with uncommitted changes' }
$lines = @(
    "Automated system tests, $(Get-Date -Format 'yyyy-MM-dd'), commit $commit, long run $SoakMinutes min.",
    '',
    '| ID | Result | Tests |',
    '|---|---|---|')
foreach ($item in $covered | Group-Object Item | Sort-Object Name)
{
    $states = @($item.Group.Result | Sort-Object -Unique)
    $result = if ($states -contains 'Failed') { 'NG' } elseif ($states.Count -eq 1 -and $states[0] -eq 'Passed') { 'OK' } else { 'not run' }
    if ($result -eq 'OK' -and $item.Name -like 'PF-*' -and $SoakMinutes -lt $fullSoakMinutes) { $result = "short run only ($SoakMinutes min)" }
    $lines += "| $($item.Name) | $result | $(($item.Group.Test | Sort-Object) -join ', ') |"
}

Set-Content -Path $record -Value $lines -Encoding utf8NoBOM
$lines
"Written to $record."
if ($failed) { exit 1 }
