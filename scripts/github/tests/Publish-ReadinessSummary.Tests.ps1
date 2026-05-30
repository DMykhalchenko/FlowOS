Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "..\FlowOS.GitHub.psm1"
Import-Module $modulePath -Force

Describe "Test-FlowOSLiteralNewlineMarkers" {
    It "returns true for escaped newline literals" {
        Test-FlowOSLiteralNewlineMarkers -Text "line1\\nline2" | Should -BeTrue
    }

    It "returns true for standalone slash-n markers" {
        Test-FlowOSLiteralNewlineMarkers -Text "line1 /n line2" | Should -BeTrue
    }

    It "returns false for valid multi-line text" {
        $text = @"
line1
line2
"@
        Test-FlowOSLiteralNewlineMarkers -Text $text | Should -BeFalse
    }

    It "returns false when slash-n appears inside a word" {
        Test-FlowOSLiteralNewlineMarkers -Text "notes/next" | Should -BeFalse
    }
}
