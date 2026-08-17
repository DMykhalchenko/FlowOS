<#
.SYNOPSIS
  Rasterises the FlowOS wordmark into the two PNGs the transactional letter uses.

.DESCRIPTION
  #4124 — the EmailLetter shell cannot use the FlowWordmark component. It is inline SVG driven by
  `currentColor`, and inline SVG does not render in Gmail, Outlook desktop or Yahoo. So the letter
  ships a raster mark (docs/ui/components/EmailLetter/spec.md -> "The wordmark is a PNG").

  TWO files, not one: `currentColor` cannot travel into a PNG, so the theme swap that the SVG gets
  for free has to be two assets toggled by the letter's dark media block. A single mid-tone mark
  that "works on both" was considered and rejected in the spec — it is the brand mark, and a
  compromise tone is visibly wrong on both grounds.

  Geometry is the spec's, not this script's: viewBox "155 205 730 260" (the component's live crop,
  not the file's 0 0 1024 672 frame, which carries padding the component never shows), shipped at
  280x100 for the 140x50 display size.

  Chromium is the rasteriser because this host has no rsvg-convert, inkscape, imagemagick or
  cairosvg, and Chromium is already a build dependency of the screenshot harness. Re-run this after
  any change to the эталон; the PNGs are committed, so nothing in CI regenerates them.
#>
[CmdletBinding()]
param(
    [string]$Source = "docs/ui/components/FlowWordmark/brand/wordmark-mono.svg",
    [string]$OutputDirectory = "src/Web/FlowOS.Web/wwwroot/brand",
    [int]$Width = 280,
    [int]$Height = 100
)

$ErrorActionPreference = 'Stop'

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '../..')
$sourcePath = Join-Path $repoRoot $Source
$outputPath = Join-Path $repoRoot $OutputDirectory

if (-not (Test-Path $sourcePath)) { throw "Wordmark source not found: $sourcePath" }
if (-not (Test-Path $outputPath)) { New-Item -ItemType Directory -Path $outputPath | Out-Null }

$chromium = @('chromium', 'chromium-browser', 'google-chrome', 'chrome') |
    ForEach-Object { Get-Command $_ -ErrorAction SilentlyContinue } |
    Select-Object -First 1
if (-not $chromium) { throw "No Chromium/Chrome on PATH; it is the rasteriser." }

# The <svg> element is rewritten rather than the file being loaded as-is: the source carries the full
# 0 0 1024 672 frame, and the crop is the whole point.
$svg = Get-Content $sourcePath -Raw
$inner = $svg.Substring($svg.IndexOf('>') + 1)
$inner = $inner.Substring(0, $inner.LastIndexOf('</svg>'))

# --sumi light / --sumi dark, the radzen-theme.css literals (spec.md -> Tokens).
$inks = [ordered]@{ 'wordmark-light@2x.png' = '#2a2620'; 'wordmark-dark@2x.png' = '#ebe2cf' }

foreach ($file in $inks.Keys) {
    $ink = $inks[$file]
    $page = @"
<!doctype html><html><head><meta charset="utf-8"><style>
html,body{margin:0;padding:0;background:transparent}
svg{display:block;width:${Width}px;height:${Height}px;color:$ink}
</style></head><body><svg xmlns="http://www.w3.org/2000/svg" viewBox="155 205 730 260" preserveAspectRatio="xMidYMid meet">$inner</svg></body></html>
"@

    $temp = Join-Path ([System.IO.Path]::GetTempPath()) ("flowos-wordmark-" + [guid]::NewGuid() + ".html")
    Set-Content -Path $temp -Value $page -Encoding utf8

    $target = Join-Path $outputPath $file
    # --default-background-color=00000000 is what keeps the alpha channel; without it the letter's
    # paper tone is baked in and the dark mark sits on a light rectangle.
    # --window-size MUST be quoted. Unquoted, PowerShell reads `280,100` as an array and passes two
    # arguments; Chromium then prints "Invalid --window-size specification ignored" to stderr, falls
    # back to its 800x600 default, and still writes a PNG and exits 0. The first run of this script
    # shipped a 780x493 mark that way — the file existed, so nothing looked wrong.
    & $chromium.Source --headless --disable-gpu --hide-scrollbars `
        --force-device-scale-factor=1 --default-background-color=00000000 `
        "--window-size=$Width,$Height" "--screenshot=$target" $temp | Out-Null

    Remove-Item $temp -Force
    if (-not (Test-Path $target)) { throw "Chromium produced no file for $file" }

    # Read the IHDR back rather than trusting the flag: see above.
    $bytes = [System.IO.File]::ReadAllBytes($target)
    $actualWidth = [System.BitConverter]::ToUInt32(($bytes[19..16]), 0)
    $actualHeight = [System.BitConverter]::ToUInt32(($bytes[23..20]), 0)
    if ($actualWidth -ne $Width -or $actualHeight -ne $Height) {
        throw "$file is ${actualWidth}x${actualHeight}, expected ${Width}x${Height}."
    }

    Write-Host "✓ $file  (${actualWidth}x${actualHeight}, $ink)"
}
