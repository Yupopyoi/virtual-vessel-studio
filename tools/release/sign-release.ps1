<#
.SYNOPSIS
Signs the package of a draft release, so that installed applications can update to it.

.DESCRIPTION
Run by the maintainer, in a terminal, after the Release workflow has built a version and before the draft is
published (development workflow 21). It is apart from the build on purpose: the build starts at GitHub's
request, and a signature made there would be one that whoever takes over the GitHub account can get (system
design 15.43). So sign only a version you are releasing yourself.

It signs the package as built on this PC, not as downloaded from GitHub: a package changed there does not fit
the signature. Without these files a release still works, but applications only point to its page.

.PARAMETER Version
The version, such as 1.0.0.

.PARAMETER Folder
The folder build-release.ps1 wrote the package to. By default the runner's, or this repository's when the
runner has none.

.PARAMETER KeyFile
Where the key is kept; the folder .vvs-release of the Windows user by default.

.PARAMETER NoUpload
Writes update.json and update.json.sig beside the package only.

.EXAMPLE
pwsh tools/release/sign-release.ps1 -Version 1.0.0
#>
param(
    [Parameter(Mandatory = $true)] [string] $Version,
    [string] $Folder,
    [string] $KeyFile,
    [switch] $NoUpload
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'update-signing.ps1')
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$zipName = "VirtualVesselStudio-v$Version-win-x64.zip"
if (-not $KeyFile) { $KeyFile = Get-DefaultUpdateKeyFile }
if (-not $Folder)
{
    $Folder = 'C:\actions-runner\_work\virtual-vessel-studio\virtual-vessel-studio\build\release', (Join-Path $repository 'build\release') |
        Where-Object { Test-Path (Join-Path $_ $zipName) } | Select-Object -First 1
    if (-not $Folder) { throw "$zipName is neither in the runner's folder nor in this repository's build/release; give -Folder." }
}

$zip = (Resolve-Path (Join-Path $Folder $zipName)).Path
if (-not $NoUpload)
{
    $isDraft = gh release view "v$Version" --json isDraft --jq .isDraft
    if ($LASTEXITCODE -ne 0) { throw "There is no release v$Version on GitHub." }
    if ($isDraft -ne 'true') { throw "The release v$Version is published already; what users download is not changed afterwards." }
}

"Signing $zip"
"  built $((Get-Item $zip).LastWriteTime), SHA-256 $((Get-FileHash -Algorithm SHA256 $zip).Hash.ToLowerInvariant())"
$key = Open-UpdateKey $KeyFile (Read-UpdatePassword 'Password of the key')

# A signature by a key the installed versions do not know would be refused by all of them.
$known = Get-Content (Join-Path $repository 'unity\VirtualVesselStudio\Assets\VirtualVessel\Application\Updates\Runtime\UpdateKeys.cs') -Raw
if (-not $known.Contains((Get-UpdateKeyLine $key).TrimEnd(','))) { throw 'This key is not in UpdateKeys.cs (development workflow 21.2).' }
$files = Write-UpdateManifest -Zip $zip -Version $Version -Key $key
if ($NoUpload) { "Wrote $($files -join ' and ')."; return }
gh release upload "v$Version" @files --clobber
if ($LASTEXITCODE -ne 0) { throw 'The upload failed.' }
"Signed v$Version and uploaded the signature to the draft. Check it on GitHub and publish it by hand."
