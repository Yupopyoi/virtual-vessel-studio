# What a release needs for the application's own updates (app update detailed design 5, 9): the list of the package's
# files, and the signed manifest. Dot-sourced by build-release.ps1 and update-key.ps1.

Add-Type -AssemblyName System.Security.Cryptography.ProtectedData

function Get-DefaultUpdateKeyFile
{
    # Outside the repository and outside the application's own data, which its settings screen can delete.
    return Join-Path $env:USERPROFILE '.vvs-release\update-key.dpapi'
}

function Save-UpdateKey([System.Security.Cryptography.RSA] $Key, [string] $Path)
{
    New-Item -ItemType Directory -Force (Split-Path $Path -Parent) | Out-Null
    [System.IO.File]::WriteAllBytes($Path, [System.Security.Cryptography.ProtectedData]::Protect($Key.ExportPkcs8PrivateKey(), $null, 'CurrentUser'))
}

function Open-UpdateKey([string] $Path)
{
    if (-not (Test-Path $Path)) { throw "There is no update key at $Path. Make or restore it with tools/release/update-key.ps1 (development workflow 21.2)." }
    $key = [System.Security.Cryptography.RSA]::Create()
    $read = 0
    $key.ImportPkcs8PrivateKey([System.Security.Cryptography.ProtectedData]::Unprotect([System.IO.File]::ReadAllBytes($Path), $null, 'CurrentUser'), [ref] $read)
    return $key
}

function Get-UpdateKeyLine([System.Security.Cryptography.RSA] $Key)
{
    $public = $Key.ExportParameters($false)
    return "new UpdateKey(`"$([Convert]::ToBase64String($public.Modulus))`", `"$([Convert]::ToBase64String($public.Exponent))`"),"
}

# Every file of the package with '/' between folders, itself included: what the updater replaces, and nothing else.
function Write-PackageFileList([string] $Stage)
{
    $list = Join-Path $Stage 'package-files.txt'
    [System.IO.File]::WriteAllText($list, '')
    $files = Get-ChildItem $Stage -Recurse -File -Force | ForEach-Object { [System.IO.Path]::GetRelativePath($Stage, $_.FullName).Replace('\', '/') } | Sort-Object -CaseSensitive
    [System.IO.File]::WriteAllText($list, (($files -join "`n") + "`n"))
}

# update.json and update.json.sig beside the package; returns their paths.
function Write-UpdateManifest([string] $Zip, [string] $Stage, [string] $Version, [string] $KeyFile)
{
    $manifest = Join-Path (Split-Path $Zip -Parent) 'update.json'
    $content = [ordered]@{
        schemaVersion = 1
        version = $Version
        package = Split-Path $Zip -Leaf
        size = (Get-Item $Zip).Length
        sha256 = (Get-FileHash -Algorithm SHA256 $Zip).Hash.ToLowerInvariant()
        unpackedSize = [long] (Get-ChildItem $Stage -Recurse -File -Force | Measure-Object -Property Length -Sum).Sum
    }
    [System.IO.File]::WriteAllText($manifest, (($content | ConvertTo-Json) + "`n"))
    $key = Open-UpdateKey $KeyFile
    $signature = $key.SignData([System.IO.File]::ReadAllBytes($manifest), 'SHA256', [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [System.IO.File]::WriteAllText("$manifest.sig", [Convert]::ToBase64String($signature) + "`n")
    return $manifest, "$manifest.sig"
}
