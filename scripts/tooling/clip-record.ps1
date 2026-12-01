# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
    Records a take of a scenario on a stand: JPEG frames and timeline.json, outside the repository (#11802).
.DESCRIPTION
    Runs tests/UI ReelTakeTests / GuideTakeTests with the environment they read. The scenario is a help article's slug
    or a path to a scenario file kept OUTSIDE the repository (the same frontmatter format; keys the parser does not
    know are skipped). The take is written to <Out>/<name>-<format>/{frames/*.jpg, timeline.json}; <Out> must be
    outside the repository too. The data comes from the stand state catalogue and the sign-in goes through the
    stand's signed door; requests to any other host than the stand are not sent.
    -Format reel is a phone, 390x844 at scale 3; -Format guide is a desktop, 1280x720 at scale 1.5.
.EXAMPLE
    pwsh scripts/tooling/clip-record.ps1 -Scenario create-class -Format reel -Out ~/takes -BaseUrl https://<staging>
.EXAMPLE
    pwsh scripts/tooling/clip-record.ps1 -Scenario ~/scenarios/first-class.md -Format guide -Out ~/takes -BaseUrl https://<staging> -Build 3bb03d1531e0
#>
param(
    [Parameter(Mandatory)][string]$Scenario,
    [Parameter(Mandatory)][ValidateSet('reel', 'guide')][string]$Format,
    [Parameter(Mandatory)][string]$Out,
    # The stand to record on, a local one too. Default: FLOWOS_E2E_BASE_URL.
    [string]$BaseUrl = $env:FLOWOS_E2E_BASE_URL,
    # The catalogue's stand the data states are taken on (staging | demo).
    [string]$Stand = 'staging',
    # The commit the stand runs, named in timeline.json. Without it the timeline says «unknown».
    [string]$Build = '',
    # Keep the state's current generation instead of resetting it to a new one.
    [switch]$NoReset
)

$ErrorActionPreference = 'Stop'
if (-not $BaseUrl) { throw 'Give -BaseUrl (or set FLOWOS_E2E_BASE_URL): the stand to record on.' }

$repo = (git -C $PSScriptRoot rev-parse --show-toplevel).Trim()
$env:FLOWOS_CLIP_SCENARIO = if (Test-Path $Scenario) { (Resolve-Path $Scenario).Path } else { $Scenario }
$env:FLOWOS_CLIP_OUT = [IO.Path]::GetFullPath($Out)
$env:FLOWOS_E2E_BASE_URL = $BaseUrl
$env:FLOWOS_CLIP_STAND = $Stand
$env:FLOWOS_CLIP_BUILD = $Build
$env:FLOWOS_CLIP_RESET = if ($NoReset) { '0' } else { '1' }
if (-not $env:FLOWOS_E2E_CHROMIUM_PATH) {
    $found = Get-Command chromium, chromium-browser, google-chrome -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($found) { $env:FLOWOS_E2E_CHROMIUM_PATH = $found.Source }
}

$class = if ($Format -eq 'reel') { 'ReelTakeTests' } else { 'GuideTakeTests' }
dotnet test (Join-Path $repo 'tests/UI/FlowOS.UI.E2E.Tests') --filter "FullyQualifiedName~$class" --logger 'console;verbosity=detailed'
exit $LASTEXITCODE
