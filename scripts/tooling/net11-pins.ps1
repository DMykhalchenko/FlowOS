#Requires -Version 7.0
<#
.SYNOPSIS
    Moves the central package pins to their net11 line, in THIS working copy only, for the net11 canary (#11160).
.DESCRIPTION
    Directory.Packages.props pins every Microsoft.*, System.* and Npgsql package to the 10.0.x line. For a net11 build each
    of those needs its latest stable 11.x; Microsoft.CodeAnalysis.CSharp moves to its latest stable (the audit of #11147 found
    5.9.0 was needed). A package that has no stable 11.x yet keeps its pin and is listed, so the report can say why it
    stayed.

    It edits the file in place and prints what it changed. Run it only on a throw-away checkout (the canary workflow's
    runner); main never carries these versions. -Check reads and prints and writes nothing.

    Covered by tests/Scripts/Test-Net11CanaryReport.ps1 (the version selection).
.EXAMPLE
    pwsh scripts/tooling/net11-pins.ps1
#>
param(
    [string]$Props = (Join-Path (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path "Directory.Packages.props"),
    [switch]$Check
)

$ErrorActionPreference = "Stop"

function Select-LatestStable {
    param([string[]]$Versions, [string]$Major)

    $Versions |
        Where-Object { $_ -match "^$Major\.\d+\.\d+$" } |
        Sort-Object { [version]$_ } |
        Select-Object -Last 1
}

$text = Get-Content -LiteralPath $Props -Raw
$kept = [System.Collections.Generic.List[string]]::new()
$changed = [System.Collections.Generic.List[string]]::new()

$pattern = '<PackageVersion Include="(?<id>[^"]+)" Version="(?<ver>[^"]+)"'
$result = [regex]::Replace($text, $pattern, {
        param($m)
        $id = $m.Groups["id"].Value
        $ver = $m.Groups["ver"].Value

        $isCodeAnalysis = $id -eq "Microsoft.CodeAnalysis.CSharp"
        $isNet10Line = $ver -match '^10\.' -and $id -match '^(Microsoft\.|System\.|Npgsql)'
        if (-not ($isCodeAnalysis -or $isNet10Line)) { return $m.Value }

        $index = Invoke-RestMethod -Uri "https://api.nuget.org/v3-flatcontainer/$($id.ToLowerInvariant())/index.json"
        $major = if ($isCodeAnalysis) { "5" } else { "11" }
        $latest = Select-LatestStable -Versions $index.versions -Major $major
        if (-not $latest) {
            $kept.Add("$id $ver (no stable $major.x on nuget)")
            return $m.Value
        }

        if ($latest -eq $ver) { return $m.Value }
        $changed.Add("$id $ver -> $latest")
        return $m.Value.Replace("Version=`"$ver`"", "Version=`"$latest`"")
    })

# Microsoft.CodeAnalysis.CSharp requires Microsoft.CodeAnalysis.Common at exactly its own version, and with central transitive
# pinning on, a different version of Common reached through EF Design is NU1107 on every Infrastructure project. Pin both together.
$csharp = [regex]::Match($result, 'Include="Microsoft\.CodeAnalysis\.CSharp" Version="(?<v>[^"]+)"')
if ($csharp.Success -and $result -notmatch 'Include="Microsoft\.CodeAnalysis\.Common"') {
    $v = $csharp.Groups["v"].Value
    $result = $result.Replace($csharp.Value + " />", $csharp.Value + " />`n    <PackageVersion Include=`"Microsoft.CodeAnalysis.Common`" Version=`"$v`" />")
    $changed.Add("Microsoft.CodeAnalysis.Common (added) -> $v")
}

if (-not $Check) {
    Set-Content -LiteralPath $Props -Value $result -NoNewline
}

Write-Host "net11 pins: $($changed.Count) moved, $($kept.Count) kept$(if ($Check) { ' (check only, nothing written)' })"
$changed | ForEach-Object { Write-Host "  $_" }
$kept | ForEach-Object { Write-Host "  kept: $_" -ForegroundColor Yellow }
