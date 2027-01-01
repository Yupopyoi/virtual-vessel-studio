<#
.SYNOPSIS
Builds the updater and runs its tests.

.DESCRIPTION
Configures native/updater with CMake (Visual Studio, x64), builds it, and runs its tests (app update detailed
design 6). The program stays in native/updater/build/<configuration>; the release script puts it into the package.
It is not a Unity plugin, so the Editor may stay open.

.PARAMETER Configuration
Release (default) or Debug.

.PARAMETER SkipTests
Builds without running the native tests.

.EXAMPLE
pwsh tools/native/build-updater.ps1
#>
param(
    [ValidateSet('Release', 'Debug')] [string] $Configuration = 'Release',
    [switch] $SkipTests
)

$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$source = Join-Path $root 'native\updater'
$build = Join-Path $source 'build'

function Invoke-Tool([string] $Tool, [string[]] $Arguments)
{
    & $Tool @Arguments
    if ($LASTEXITCODE -ne 0)
    {
        throw "$Tool $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

Invoke-Tool 'cmake' @('-S', $source, '-B', $build, '-A', 'x64')
Invoke-Tool 'cmake' @('--build', $build, '--config', $Configuration)
if (-not $SkipTests)
{
    Invoke-Tool 'ctest' @('--test-dir', $build, '-C', $Configuration, '--output-on-failure')
}

"Built $(Join-Path $build "$Configuration\VirtualVesselStudio.Updater.exe")."
