<#
.SYNOPSIS
Fetches ufbx's source for the model plugin.

.DESCRIPTION
Puts ufbx.c, ufbx.h, and LICENSE from the commit in native/model/ufbx.json into native/model/third_party/ufbx,
checking the archive's hash. tools/native/build-model.ps1 runs this; the result is kept out of Git.
#>
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$manifest = Get-Content -Raw (Join-Path $root 'native/model/ufbx.json') | ConvertFrom-Json
$target = Join-Path $root 'native\model\third_party\ufbx'
$cache = Join-Path $root 'build\deps\ufbx'
$stamp = Join-Path $target '.fetched'

if ((Test-Path $stamp) -and (Get-Content -Raw $stamp).Trim() -eq $manifest.commit)
{
    "ufbx $($manifest.version) is in place."
    return
}

New-Item -ItemType Directory -Force $cache | Out-Null
$source = Join-Path $cache "ufbx-$($manifest.commit).tar.gz"
if (-not ((Test-Path $source) -and (Get-FileHash -Algorithm SHA256 $source).Hash -ieq $manifest.sourceSha256))
{
    Invoke-WebRequest -Uri "https://codeload.github.com/ufbx/ufbx/tar.gz/$($manifest.commit)" -OutFile $source
    $actual = (Get-FileHash -Algorithm SHA256 $source).Hash
    if ($actual -ine $manifest.sourceSha256)
    {
        Remove-Item $source
        throw "The ufbx archive has hash $actual, not $($manifest.sourceSha256)."
    }
}

if (Test-Path $target)
{
    Remove-Item -Recurse -Force $target
}

New-Item -ItemType Directory -Force $target | Out-Null
# The tar of Windows 10 and later, by path, as fetch-rnnoise.ps1 does: a GNU tar earlier on PATH (Git for
# Windows) reads "E:" in a path as a remote host. Only the three files the plugin uses are taken out.
$tar = Join-Path $env:SystemRoot 'System32\tar.exe'
$prefix = (& $tar -tzf $source | Select-Object -First 1).TrimEnd('/')
& $tar -xzf $source -C $target --strip-components=1 "$prefix/ufbx.c" "$prefix/ufbx.h" "$prefix/LICENSE"
if ($LASTEXITCODE -ne 0) { throw 'Could not unpack the ufbx source.' }
Set-Content -Path $stamp -Value $manifest.commit -NoNewline
"ufbx $($manifest.version) is in $target."
