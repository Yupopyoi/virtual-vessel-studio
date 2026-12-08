<#
.SYNOPSIS
Prepares a fresh clone for development: fetches MediaPipe and builds every native plugin.

.DESCRIPTION
Native plugins (tools/native/build-*.ps1) and MediaPipe with its models (tools/deps/fetch-mediapipe.ps1)
are not in Git. Without them the project compiles and starts, but capture, encoding, streaming, the
desktop mascot, and the other features they serve do not work. This script runs them all, the same
steps the release build runs (development workflow 14), after checking the tools they need.

Run it once after cloning, and again after pulling a change to native/ or to the MediaPipe version.
Close the Unity Editor first: it keeps loaded plugins locked.

.PARAMETER SkipTests
Builds the native plugins without running their tests.

.EXAMPLE
pwsh tools/setup-dev.ps1
#>
param(
    [switch] $SkipTests
)

$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

# What the steps need; each missing one is named with where to get it, before anything runs.
$missing = @()
if ($PSVersionTable.PSVersion.Major -lt 7)
{
    $missing += 'PowerShell 7 (run this script with pwsh, not Windows PowerShell)'
}

if (-not (Get-Command cmake -ErrorAction SilentlyContinue))
{
    $missing += 'CMake (Visual Studio''s "Desktop development with C++" installs it; run from a Developer PowerShell, or put cmake on PATH)'
}

if (-not (Get-Command git -ErrorAction SilentlyContinue))
{
    $missing += 'Git'
}
else
{
    & git lfs version *> $null
    if ($LASTEXITCODE -ne 0)
    {
        $missing += 'Git LFS (then run "git lfs pull" for the sample models)'
    }
}

if ($missing.Count -gt 0)
{
    Write-Host 'Install these first:'
    $missing | ForEach-Object { Write-Host "  - $_" }
    exit 1
}

if (Get-Process Unity -ErrorAction SilentlyContinue)
{
    Write-Warning 'A Unity Editor is running. If it has this project open, close it first; it keeps loaded plugins locked.'
}

# Every native plugin, so one added later is built without changing this script.
$steps = @(Get-ChildItem (Join-Path $root 'tools\native') -Filter 'build-*.ps1' | Sort-Object Name | ForEach-Object { $_.FullName })
$steps += Join-Path $root 'tools\deps\fetch-mediapipe.ps1'

foreach ($step in $steps)
{
    $arguments = @('-NoProfile', '-File', $step)
    if ($SkipTests -and $step -like '*\tools\native\*')
    {
        $arguments += '-SkipTests'
    }

    Write-Host "== $([System.IO.Path]::GetFileName($step))"
    & pwsh @arguments
    if ($LASTEXITCODE -ne 0)
    {
        throw "$([System.IO.Path]::GetFileName($step)) failed (exit code $LASTEXITCODE)."
    }
}

Write-Host 'Ready. Open unity/VirtualVesselStudio in Unity Hub.'
