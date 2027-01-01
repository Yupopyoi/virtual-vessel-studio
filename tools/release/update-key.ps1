<#
.SYNOPSIS
Makes, backs up, and restores the key that signs updates, and prints its public half.

.DESCRIPTION
An application updates itself only with a package signed by this key (app update detailed design 5), so
whoever has it can put a program on every user's PC, and without it no installed version can update. It
stays on the maintainer's PC, outside the repository, encrypted for the Windows user (DPAPI): a copy of
the file is of no use on another PC or to another user. A backup is encrypted with a password instead and
belongs somewhere other than this PC. Neither the key nor the password is ever printed.

Run it in a terminal: the password is asked for, not given as an argument, which the history would keep.

.PARAMETER Create
Makes a new key and its backup, and refuses when there is a key already.

.PARAMETER Restore
Puts the key of a backup on this PC, such as a new one, and refuses when there is a key already.

.PARAMETER Backup
The backup's file: written with -Create or on its own, read with -Restore.

.PARAMETER Public
Prints the line of the public key for UpdateKeys.cs.

.PARAMETER KeyFile
Where the key is kept; the folder .vvs-release of the Windows user by default.

.EXAMPLE
pwsh tools/release/update-key.ps1 -Create -Backup E:\vvs-update-key.pem
pwsh tools/release/update-key.ps1 -Restore -Backup E:\vvs-update-key.pem
pwsh tools/release/update-key.ps1 -Public
#>
param(
    [switch] $Create,
    [switch] $Restore,
    [string] $Backup,
    [switch] $Public,
    [string] $KeyFile
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'update-signing.ps1')
if (-not $KeyFile) { $KeyFile = Get-DefaultUpdateKeyFile }

function Read-Password([string] $Prompt)
{
    return [System.Net.NetworkCredential]::new('', (Read-Host -AsSecureString $Prompt)).Password
}

function Write-Backup([System.Security.Cryptography.RSA] $Key, [string] $Path)
{
    if (Test-Path $Path) { throw "$Path exists already; choose another name." }
    New-Item -ItemType Directory -Force (Split-Path ([System.IO.Path]::GetFullPath($Path)) -Parent) | Out-Null
    while ($true)
    {
        $password = Read-Password 'Password for the backup (12 characters or more)'
        if ($password.Length -lt 12) { Write-Host 'Too short.'; continue }
        if ($password -cne (Read-Password 'The same password again')) { Write-Host 'The two are not the same.'; continue }
        break
    }

    $parameters = [System.Security.Cryptography.PbeParameters]::new('Aes256Cbc', 'SHA256', 600000)
    [System.IO.File]::WriteAllText($Path, $Key.ExportEncryptedPkcs8PrivateKeyPem($password, $parameters) + "`n")
    "Wrote the backup to $Path. Keep it off this PC, and the password apart from it."
}

if (($Create -or $Restore) -and (Test-Path $KeyFile)) { throw "There is a key already: $KeyFile. Updates signed with another one do not reach the versions that know this one." }
if ($Create)
{
    if (-not $Backup) { throw 'Give -Backup <file> as well: without the key no installed version can update.' }
    $key = [System.Security.Cryptography.RSA]::Create(3072)

    # The backup first: a key without one must not come into use.
    Write-Backup $key $Backup
    Save-UpdateKey $key $KeyFile
    "Wrote the key to $KeyFile. Its line for UpdateKeys.cs:"
    Get-UpdateKeyLine $key
}
elseif ($Restore)
{
    if (-not $Backup) { throw 'Give -Backup <file>, the backup to restore.' }
    $key = [System.Security.Cryptography.RSA]::Create()
    $key.ImportFromEncryptedPem([System.IO.File]::ReadAllText($Backup), (Read-Password 'Password of the backup'))
    Save-UpdateKey $key $KeyFile
    "Restored the key to $KeyFile. Its line in UpdateKeys.cs:"
    Get-UpdateKeyLine $key
}
elseif ($Backup)
{
    Write-Backup (Open-UpdateKey $KeyFile) $Backup
}
elseif ($Public)
{
    Get-UpdateKeyLine (Open-UpdateKey $KeyFile)
}
else
{
    throw 'Give -Create, -Restore, -Backup, or -Public; see Get-Help.'
}
