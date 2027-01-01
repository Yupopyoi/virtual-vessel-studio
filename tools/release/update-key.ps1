<#
.SYNOPSIS
Makes the key that signs updates, with its backup, and prints its public half.

.DESCRIPTION
An application updates itself only with a package signed by this key (system design 15.43), so whoever has
it can put a program on every user's PC, and without it no installed version can update. Its file is
encrypted with a password, which is asked for at every signing and never kept: a program that runs on
this PC, the Release runner included, cannot sign with the file alone. The backup is a copy of the same
file and belongs somewhere other than this PC, and the password somewhere other than the backup. Neither
the key nor the password is ever printed.

Run it in a terminal. To move to another PC, copy the backup to the place -Public names.

.PARAMETER Create
Makes a new key. Refuses when there is one already.

.PARAMETER Backup
With -Create, where the copy of the key's file goes, such as a USB drive.

.PARAMETER Public
Prints the line of the public key for UpdateKeys.cs; asks for the password.

.PARAMETER KeyFile
Where the key is kept; the folder .vvs-release of the Windows user by default.

.EXAMPLE
pwsh tools/release/update-key.ps1 -Create -Backup F:\vvs-update-key.pem
pwsh tools/release/update-key.ps1 -Public
#>
param(
    [switch] $Create,
    [string] $Backup,
    [switch] $Public,
    [string] $KeyFile
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'update-signing.ps1')
if (-not $KeyFile) { $KeyFile = Get-DefaultUpdateKeyFile }
if ($Create)
{
    if (Test-Path $KeyFile) { throw "There is a key already: $KeyFile. Updates signed with another one do not reach the versions that know this one." }
    if (-not $Backup) { throw 'Give -Backup <file> as well: without the key no installed version can update.' }
    if (Test-Path $Backup) { throw "$Backup exists already; choose another name." }
    while ($true)
    {
        $password = Read-UpdatePassword 'Password for the key (12 characters or more)'
        if ($password.Length -lt 12) { Write-Host 'Too short.'; continue }
        if ($password -cne (Read-UpdatePassword 'The same password again')) { Write-Host 'The two are not the same.'; continue }
        break
    }

    $key = [System.Security.Cryptography.RSA]::Create(3072)

    # The backup first: a key without one must not come into use.
    Save-UpdateKey $key $Backup $password
    Save-UpdateKey $key $KeyFile $password
    "Wrote the key to $KeyFile and its backup to $Backup. Keep the backup off this PC, and the password apart from it."
    'The line for UpdateKeys.cs:'
    Get-UpdateKeyLine $key
}
elseif ($Public)
{
    "The key is in $KeyFile. Its line for UpdateKeys.cs:"
    Get-UpdateKeyLine (Open-UpdateKey $KeyFile (Read-UpdatePassword 'Password of the key'))
}
else
{
    throw 'Give -Create or -Public; see Get-Help.'
}
