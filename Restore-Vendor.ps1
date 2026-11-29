$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 does not load the zip API by default.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$destination = Join-Path $PSScriptRoot 'vendor\HIDMaestro.Core.dll'
$expectedDll = '2BE992016FD4FAD1B506FE4448AC14DFD410E586237E9345D75D772A6BCF4575'
if ((Test-Path -LiteralPath $destination) -and (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash -eq $expectedDll) { return }
$cache = Join-Path $PSScriptRoot 'artifacts\downloads'
New-Item -ItemType Directory -Path $cache -Force | Out-Null
$archive = Join-Path $cache 'HIDMaestro-v2.4.1.zip'
$expectedArchive = '5A1050FC071F1A0129EDAD3AC4D5772BDECB65F74A194C1667F60BB9FD16B9E8'
if (-not (Test-Path -LiteralPath $archive)) {
    Invoke-WebRequest -Uri 'https://github.com/hifihedgehog/HIDMaestro/releases/download/v2.4.1/HIDMaestro-v2.4.1.zip' -OutFile $archive
}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expectedArchive) { throw 'HIDMaestro archive hash mismatch; download not used.' }
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $entries = @($zip.Entries | Where-Object { $_.FullName -eq 'HIDMaestro.Core.dll' })
    if ($entries.Count -ne 1) { throw 'HIDMaestro.Core.dll is missing from the pinned archive root.' }
    $temporary = $destination + '.new'
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[0], $temporary, $true)
    if ((Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash -ne $expectedDll) { throw 'HIDMaestro DLL hash mismatch; library not used.' }
    Move-Item -LiteralPath $temporary -Destination $destination -Force
} finally { $zip.Dispose() }
Write-Output 'Restored pinned HIDMaestro.Core 2.4.1. No drivers installed.'
