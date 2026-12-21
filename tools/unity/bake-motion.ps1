<#
.SYNOPSIS
Bakes a part of a tracking recording into a motion of the app's own: the rotations as JSON, then a .vrma.

.DESCRIPTION
Runs the developer tool RecordingMotionBake (avatar detailed design 7.12), an explicit PlayMode test, in a
mirrored copy of the working tree, so the Editor can stay open. It replays the recording as the app runs it on
the sample model and writes the rotations the avatar takes, 30 a second, from -From to -To seconds; then
tools/motion/bake_vrma.py turns them into a VRM animation. Only the user's own recordings, with their consent,
become motions of the app.

.PARAMETER Recording
A recording file name in Cache/TrackingRecordings, such as 20261220-054359.vvtrack, or a full path.

.PARAMETER From
.PARAMETER To
Seconds from the recording's start.

.PARAMETER Output
The .vrma to write; the JSON is written beside it.

.PARAMETER ArmForward
How many degrees the upper arms lean further toward the front while raised; 0 for none.

.PARAMETER Pieces
The stretches the motion is made of, in seconds from -From, one after another, such as "0:0.8,1.7:2.07,2.07:3.23x4";
"x4" repeats a stretch four times. Where a stretch does not go on from the one before, the movement going on from
there fades into it. A repeated stretch is bent a little at a time so its end leads straight back into its start.

.PARAMETER Speed
How many times as fast the movement plays; 1 as recorded. The return keeps its length.

.PARAMETER StraightFingers
Keeps every finger straight, turned as its hand.

.PARAMETER ReturnSeconds
How long the motion eases back to its first pose at its end; 0 for not at all.

.EXAMPLE
pwsh tools/unity/bake-motion.ps1 -Recording 20261220-054359.vvtrack -From 1.3 -To 7.9 -Pieces "0:0.8,2.43:2.77,2.77:3.97x4" -Output build/motion/wave.vrma -ReturnSeconds 0.8 -ArmForward 30 -Speed 1.25 -StraightFingers
#>
param(
    [Parameter(Mandatory = $true)] [string] $Recording,
    [Parameter(Mandatory = $true)] [double] $From,
    [Parameter(Mandatory = $true)] [double] $To,
    [Parameter(Mandatory = $true)] [string] $Output,
    [double] $ReturnSeconds = 0,
    [double] $ArmForward = 0,
    [string] $Pieces,
    [double] $Speed = 1,
    [switch] $StraightFingers
)

$ErrorActionPreference = 'Stop'
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not [IO.Path]::IsPathRooted($Recording))
{
    $Recording = Join-Path $env:LOCALAPPDATA ('VirtualVesselStudio\Data\Cache\TrackingRecordings\' + $Recording)
}

$folder = Split-Path -Parent ([IO.Path]::GetFullPath($Output))
New-Item -ItemType Directory -Force $folder | Out-Null
$json = [IO.Path]::ChangeExtension([IO.Path]::GetFullPath($Output), '.json')
$variables = @{
    VV_BAKE_RECORDING = $Recording
    VV_BAKE_FROM = $From.ToString([Globalization.CultureInfo]::InvariantCulture)
    VV_BAKE_TO = $To.ToString([Globalization.CultureInfo]::InvariantCulture)
    VV_BAKE_OUT = $json
}

foreach ($name in $variables.Keys) { Set-Item "env:$name" $variables[$name] }
try
{
    & (Join-Path $PSScriptRoot 'run-tests.ps1') -Copy -Platform PlayMode -Filter 'VirtualVessel.Avatar.Tests.RecordingMotionBake' -Output (Join-Path $folder 'run')
}
finally
{
    foreach ($name in $variables.Keys) { Remove-Item "env:$name" -ErrorAction SilentlyContinue }
}

if (-not (Test-Path $json))
{
    throw "The bake wrote nothing; see $(Join-Path $folder 'run')."
}

$extraArguments = @()
if ($Pieces) { $extraArguments += @('--pieces', $Pieces) }
if ($StraightFingers) { $extraArguments += '--straight-fingers' }
# The tool reads the JSON on standard input and writes the VRM animation on standard output, so it opens no files by
# the paths it is given; redirecting through Start-Process keeps the bytes as they are.
$script = Join-Path $repository 'tools\motion\bake_vrma.py'
$arguments = @('-I', "`"$script`"", '--return-seconds', $ReturnSeconds.ToString([Globalization.CultureInfo]::InvariantCulture), '--arm-forward', $ArmForward.ToString([Globalization.CultureInfo]::InvariantCulture), '--speed', $Speed.ToString([Globalization.CultureInfo]::InvariantCulture)) + $extraArguments
$process = Start-Process -FilePath 'python' -ArgumentList $arguments -RedirectStandardInput $json -RedirectStandardOutput ([IO.Path]::GetFullPath($Output)) -NoNewWindow -Wait -PassThru
if ($process.ExitCode -ne 0) { throw "bake_vrma.py failed." }
