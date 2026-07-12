[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SevenZipSource,

    [ValidateSet('x64', 'Win32', 'ARM64')]
    [string]$Architecture = 'x64',

    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',

    [string]$BuildDirectory = ''
)

$ErrorActionPreference = 'Stop'
$PluginRoot = Split-Path -Parent $PSScriptRoot

if (-not $BuildDirectory) {
    $BuildDirectory = Join-Path $PluginRoot "build-$Architecture"
}

if (-not (Get-Command cmake -ErrorAction SilentlyContinue)) {
    throw "Required command 'cmake' was not found in PATH."
}

$SevenZipSource = (Resolve-Path $SevenZipSource).Path

cmake -S $PluginRoot -B $BuildDirectory `
    -A $Architecture `
    -DSEVENZIP_SOURCE_DIR="$SevenZipSource"
if ($LASTEXITCODE -ne 0) {
    throw 'CMake configuration failed.'
}

cmake --build $BuildDirectory --config $Configuration
if ($LASTEXITCODE -ne 0) {
    throw 'CMake build failed.'
}

$Dll = Join-Path $BuildDirectory "bin\$Configuration\ZpaqCodec.dll"
if (-not (Test-Path $Dll)) {
    $Dll = Join-Path $BuildDirectory "bin\ZpaqCodec.dll"
}
if (-not (Test-Path $Dll)) {
    throw "Build completed but ZpaqCodec.dll was not found."
}

Write-Host "Built: $Dll"
