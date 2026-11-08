using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// Guard for #5347: WorkspaceTileIcons.For() injects each tile's icon as raw MarkupString (a literal
// <svg>…</svg> string), so Blazor CSS isolation never stamps LauncherSheet's b-* scope onto it (WorkspacePage's, before #6368) — a bare
// `.ws-sq svg { … }` compiles to `.ws-sq svg[b-…]` and matches NOTHING, leaving every tile icon at the
// browser default (fill: black, stroke: none) instead of the spec's line-glyph treatment
// (docs/ui/pages/workspace/spec.md — Layout). bUnit has no layout engine, so this asserts the committed
// CSS keeps the ::deep form (mirrors FlowUploadCssGuardTests for the same class of defect, #2821).
public sealed class LauncherSheetIconCssGuardTests
{
    [Fact]
    public void LauncherSheet_StylesTileIcon_ViaDeep()
    {
        var css = ReadLauncherCss();

        // The style rule must scope the ANCESTOR (.ws-sq) via ::deep, not the svg itself.
        var deepRule = Regex.Match(
            css,
            @"\.ws-sq\s*::deep\s*svg\s*\{(?<body>[^}]*)\}",
            RegexOptions.Singleline);
        Assert.True(deepRule.Success,
            "LauncherSheet.razor.css must style tile icons through a `.ws-sq ::deep svg` rule — a bare " +
            "scoped `.ws-sq svg {}` never reaches the MarkupString-injected <svg> (#5347/#2821).");

        var body = deepRule.Groups["body"].Value;
        Assert.Contains("fill: none", body);
        Assert.Contains("stroke: var(--sumi-2)", body);
    }

    [Fact]
    public void LauncherSheet_HasNoBareUnscopedSvgRule()
    {
        // Strip comments first — the explanatory comment above the rule legitimately spells out the
        // broken `.ws-sq svg {…}` form, and the guard must inspect real rules, not prose about them.
        var css = Regex.Replace(ReadLauncherCss(), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        // A bare `.ws-sq svg {` (not preceded by `::deep `) is the broken form that compiled to
        // `.ws-sq svg[b-…]` and matched nothing.
        var bare = Regex.Match(css, @"\.ws-sq\s+(?<!::deep\s)svg\s*\{", RegexOptions.Singleline);
        Assert.False(bare.Success,
            "A bare `.ws-sq svg {` rule is scoped to LauncherSheet and cannot reach the MarkupString-" +
            "injected icon. Use `.ws-sq ::deep svg` instead (#5347).");
    }

    // #8298 (board MeStudent): a <button> does not inherit the page font, so the person card's language key «UA» was drawn in the browser's own sans; the email line is 13/500.
    [Fact]
    public void PersonCard_LanguageKeyUsesTheSansFont_AndTheEmailIs500()
    {
        var css = Regex.Replace(ReadLauncherCss(), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var ctl = Regex.Match(css, @"\.dp-btn--ctl ::deep button,\s*\.dp-btn--ctl ::deep \.flow-lang-cycle\s*\{(?<body>[^}]*)\}", RegexOptions.Singleline);
        Assert.True(ctl.Success);
        Assert.Contains("font-family: var(--sans)", ctl.Groups["body"].Value);

        var mail = Regex.Match(css, @"\.dp-mail\s*\{(?<body>[^}]*)\}", RegexOptions.Singleline);
        Assert.True(mail.Success);
        Assert.Contains("font-weight: 500", mail.Groups["body"].Value);
    }

    private static string ReadLauncherCss()
    {
        var path = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "LauncherSheet.razor.css");
        Assert.True(File.Exists(path), $"LauncherSheet.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
