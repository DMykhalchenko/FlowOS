using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// Guard for #4041: PractitionerDirectoryPage's search icon (`SearchGlyph`) is injected as a raw
// MarkupString `<svg>` with no width/height of its own. Blazor CSS isolation only stamps the `b-*`
// scope attribute on elements it compiles from Razor markup — a MarkupString-injected `<svg>` never
// receives one, so a bare scoped `.pd-search svg {}` compiles to `.pd-search[b-…] svg[b-…]` and
// matches NOTHING, leaving the icon at its unconstrained intrinsic size (~560px, filling the results
// card). `::deep` is required to reach it, same shape as FlowRing's `.fr-check ::deep svg` precedent.
// bUnit has no layout engine, so this asserts the committed CSS keeps the ::deep form.
public sealed class PractitionerDirectorySearchIconCssGuardTests
{
    [Fact]
    public void SearchIcon_IsSized_ViaDeep()
    {
        var css = ReadCss();

        var deepRule = Regex.Match(
            css,
            @"\.pd-search\s*::deep\s*svg\s*\{(?<body>[^}]*)\}",
            RegexOptions.Singleline);
        Assert.True(deepRule.Success,
            "PractitionerDirectoryPage.razor.css must size the search icon through a " +
            "`.pd-search ::deep svg` rule — a bare scoped `.pd-search svg {}` never reaches the " +
            "MarkupString-injected SVG (#4041).");

        var body = deepRule.Groups["body"].Value;
        Assert.Contains("width: 16px", body);
        Assert.Contains("height: 16px", body);
    }

    [Fact]
    public void SearchIcon_HasNoBareUnscopedSvgRule()
    {
        // Strip comments first — prose about the broken form must not trip the guard.
        var css = Regex.Replace(ReadCss(), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var bare = Regex.Match(css, @"(?<!::deep\s)\.pd-search\s+svg\s*\{", RegexOptions.Singleline);
        Assert.False(bare.Success,
            "A bare `.pd-search svg {` rule is scoped to PractitionerDirectoryPage and cannot reach " +
            "the MarkupString-injected <svg>. Use `.pd-search ::deep svg` instead (#4041).");
    }

    private static string ReadCss()
    {
        var path = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Public",
            "PractitionerDirectoryPage.razor.css");
        Assert.True(File.Exists(path), $"PractitionerDirectoryPage.razor.css not found at {path}");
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
