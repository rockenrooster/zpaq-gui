[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Dll,

    [string]$SevenZipDirectory = "$env:ProgramFiles\7-Zip"
)

$ErrorActionPreference = 'Stop'
$Dll = (Resolve-Path $Dll).Path
$SevenZipDirectory = (Resolve-Path $SevenZipDirectory).Path
$CodecDirectory = Join-Path $SevenZipDirectory 'Codecs'

New-Item -ItemType Directory -Path $CodecDirectory -Force | Out-Null
Copy-Item $Dll (Join-Path $CodecDirectory 'ZpaqCodec.dll') -Force

$SevenZip = Join-Path $SevenZipDirectory '7z.exe'
if (Test-Path $SevenZip) {
    & $SevenZip i | Select-String -Pattern 'Zpaq'
}

Write-Host "Installed: $(Join-Path $CodecDirectory 'ZpaqCodec.dll')"
