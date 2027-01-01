# What a release needs for the application's own updates (system design 15.43): the list of the package's files, and the
# signed manifest. Dot-sourced by build-release.ps1, sign-release.ps1, and update-key.ps1.

function Get-DefaultUpdateKeyFile
{
    # Outside the repository and outside the application's own data, which its settings screen can delete.
    return Join-Path $env:USERPROFILE '.vvs-release\update-key.pem'
}

function Read-UpdatePassword([string] $Prompt)
{
    return [System.Net.NetworkCredential]::new('', (Read-Host -AsSecureString $Prompt)).Password
}

function Save-UpdateKey([System.Security.Cryptography.RSA] $Key, [string] $Path, [string] $Password)
{
    New-Item -ItemType Directory -Force (Split-Path ([System.IO.Path]::GetFullPath($Path)) -Parent) | Out-Null
    $encryption = [System.Security.Cryptography.PbeParameters]::new('Aes256Cbc', 'SHA256', 600000)
    [System.IO.File]::WriteAllText($Path, $Key.ExportEncryptedPkcs8PrivateKeyPem($Password.ToCharArray(), $encryption) + "`n")
}

function Open-UpdateKey([string] $Path, [string] $Password)
{
    if (-not (Test-Path $Path)) { throw "There is no update key at $Path (development workflow 21.2)." }
    $key = [System.Security.Cryptography.RSA]::Create()
    try { $key.ImportFromEncryptedPem([System.IO.File]::ReadAllText($Path), $Password.ToCharArray()) }
    catch { throw 'The key could not be opened; the password is probably not its own.' }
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

# update.json and update.json.sig in the folder of the package; returns their paths.
function Write-UpdateManifest([string] $Zip, [string] $Version, [System.Security.Cryptography.RSA] $Key)
{
    $archive = [System.IO.Compression.ZipFile]::OpenRead($Zip)
    try { $unpacked = [long] ($archive.Entries | Measure-Object -Property Length -Sum).Sum } finally { $archive.Dispose() }
    $manifest = Join-Path (Split-Path $Zip -Parent) 'update.json'
    $content = [ordered]@{
        schemaVersion = 1
        version = $Version
        package = Split-Path $Zip -Leaf
        size = (Get-Item $Zip).Length
        sha256 = (Get-FileHash -Algorithm SHA256 $Zip).Hash.ToLowerInvariant()
        unpackedSize = $unpacked
    }
    [System.IO.File]::WriteAllText($manifest, (($content | ConvertTo-Json) + "`n"))
    $signature = $Key.SignData([System.IO.File]::ReadAllBytes($manifest), 'SHA256', [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [System.IO.File]::WriteAllText("$manifest.sig", [Convert]::ToBase64String($signature) + "`n")
    return $manifest, "$manifest.sig"
}
