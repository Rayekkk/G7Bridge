# Builds the G7 InputBridge application icon from assets/icon/icon.html (variant A "Grafit":
# graphite tile with the G7 Pro controller drawing in assets/icon/controller.svg).
# 1. A Chromium engine renders the page headless to a 1024 px PNG
#    with a transparent background, using a throwaway profile.
# 2. System.Drawing downscales it to every icon size and packs a PNG ICO.
# The default is the WebView2 engine that ships with Windows (EdgeCore\<version>\msedge.exe);
# Chrome or Edge also work. Vivaldi does not support headless screenshots.
# Usage: .\tools\Make-Icon.ps1 [-Browser <path to msedge.exe/chrome.exe>]
param([string]$Browser = '')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$assets = Join-Path $root 'assets'
$page = Join-Path $assets 'icon\icon.html'

if (-not $Browser) {
    $core = Get-ChildItem -LiteralPath "${env:ProgramFiles(x86)}\Microsoft\EdgeCore" -Filter msedge.exe -Recurse -Depth 1 -ErrorAction SilentlyContinue |
        Sort-Object { [version]$_.Directory.Name } -Descending | Select-Object -First 1
    $Browser = @($core.FullName, "$env:ProgramFiles\Google\Chrome\Application\chrome.exe", "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe") |
        Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
}
if (-not $Browser) { throw 'No Chromium browser found; pass -Browser with the path to chrome.exe or msedge.exe.' }

$work = Join-Path ([IO.Path]::GetTempPath()) ('g7inputbridge-icon-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $master = Join-Path $work 'icon-1024.png'
    $arguments = @('--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run', '--no-default-browser-check',
                   "--user-data-dir=$work\profile", '--window-size=1024,1024', '--default-background-color=00000000',
                   "--screenshot=$master", ([Uri]$page).AbsoluteUri)
    $p = Start-Process -FilePath $Browser -ArgumentList $arguments -PassThru -WindowStyle Hidden
    if (-not $p.WaitForExit(60000)) {
        # Stop only the processes of this throwaway profile.
        Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -and $_.CommandLine.Contains($work) } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        throw "The browser did not finish within 60 s: $Browser"
    }
    if (-not (Test-Path -LiteralPath $master)) { throw "The browser did not write the icon (exit $($p.ExitCode)): $Browser" }

    $source = [System.Drawing.Image]::FromFile($master)
    try {
        if ($source.Width -ne 1024 -or $source.Height -ne 1024) { throw "Unexpected render size $($source.Width)x$($source.Height)." }
        function Resize([int]$size) {
            $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
            $g.DrawImage($source, 0, 0, $size, $size); $g.Dispose(); $bmp
        }
        $sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256
        $images = foreach ($s in $sizes) {
            $bmp = Resize $s; $ms = New-Object System.IO.MemoryStream
            $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); ,$ms.ToArray()
        }
        $ico = New-Object System.IO.MemoryStream; $wr = New-Object System.IO.BinaryWriter $ico
        $wr.Write([uint16]0); $wr.Write([uint16]1); $wr.Write([uint16]$sizes.Count)
        $offset = 6 + 16 * $sizes.Count
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }  # 0 means 256 in the ICO header
            $wr.Write([byte]$dim); $wr.Write([byte]$dim); $wr.Write([byte]0); $wr.Write([byte]0)
            $wr.Write([uint16]1); $wr.Write([uint16]32); $wr.Write([uint32]$images[$i].Length); $wr.Write([uint32]$offset)
            $offset += $images[$i].Length
        }
        foreach ($img in $images) { $wr.Write($img) }
        $wr.Flush(); [IO.File]::WriteAllBytes((Join-Path $assets 'G7InputBridge.ico'), $ico.ToArray())
        foreach ($s in 256, 32, 16) { $b = Resize $s; $b.Save((Join-Path $assets "G7InputBridge-$s.png"), [System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose() }
    } finally { $source.Dispose() }
    Copy-Item -LiteralPath $master -Destination (Join-Path $assets 'G7InputBridge-1024.png') -Force
    Write-Output "Icon written to $assets using $Browser"
} finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
