// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D41-S2/S3: hover and press of a feed row are the --state-* plane, which lightens on the dark theme. A row is pressed by a flat plane (--state-press); the keys and pills of D52-K6 are pressed by
// an inset shadow, drawn through --glyph-press (an alias of --key-press). Two different pressing ideas, so a component :hover/:active rule must name the one that fits its surface: a key writes
// --glyph-press, and a literal var(--key-press) there is refused so the alias stays the single name keys press through. A stylesheet guard, because it is a source claim a test can hold.
public sealed class FlowClassRowStateTokensCssGuardTests
{
    [Fact]
    public void ClassRow_HoverAndPress_UseTheStateTokens_NotKeyPress()
    {
        var row = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowClassRow.razor.css");
        var theme = ReadCss("src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css");

        Assert.Matches(@"\.cr--clickable:hover\s*\{\s*background:\s*var\(--state-hover\);", row);
        Assert.Matches(@"\.cr--clickable:active\s*\{\s*background:\s*var\(--state-press\);", row);
        Assert.DoesNotContain("--key-press", row);

        // The instrument must be able to answer "no": the dark theme block declares a LIGHTER --state-hover than the light one.
        Assert.Contains("--state-hover: rgba(236,228,212,.07)", theme);
        Assert.Contains("--state-hover: rgba(42,38,32,.06)", theme);
    }

    [Fact]
    public void NoComponentHoverOrPressRule_UsesKeyPress()
    {
        var root = RepoRoot();
        var offenders = Directory.EnumerateFiles(Path.Combine(root, "src", "Web", "FlowOS.Web", "Components"), "*.razor.css", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(StripComments(File.ReadAllText(f)), @"([^{}]+)\{([^{}]*)\}").Select(m => (File: Path.GetFileName(f), Sel: m.Groups[1].Value.Trim(), Body: m.Groups[2].Value)))
            .Where(r => r.File is not ("CollaborationsPage.razor.css" or "PractitionerDirectoryPage.razor.css")) // Left out of #8473 slice 2: their #8226 rows carry a state («—», «сверяется · PR #8413 …») the PR board gate cannot cite; swap them once those rows have one.
            .Where(r => IsStateRuleNamingKeyPress(r.Sel, r.Body))
            .Select(r => $"{r.File}: {r.Sel}")
            .ToList();

        Assert.True(offenders.Count == 0, $"A row is hovered and pressed by the --state-hover / --state-press plane (D41-S2/S3); a key or pill is pressed through --glyph-press, the alias of --key-press (D52-K6). A literal var(--key-press) in :hover/:active is refused. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void StateRuleDetector_RefusesKeyPress_AndAcceptsGlyphPress()
    {
        Assert.True(IsStateRuleNamingKeyPress(".cr:active", "background: var(--key-press);"));
        Assert.False(IsStateRuleNamingKeyPress(".fcal-today:active", "box-shadow: var(--glyph-press);"));
        Assert.False(IsStateRuleNamingKeyPress(".cr--clickable:active", "background: var(--state-press);"));
        Assert.False(IsStateRuleNamingKeyPress(".cr", "box-shadow: var(--key-press);"));
    }

    private static bool IsStateRuleNamingKeyPress(string selector, string body) =>
        (selector.Contains(":hover") || selector.Contains(":active")) && body.Contains("var(--key-press");

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }

    private static string StripComments(string css) => Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string ReadCss(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        return Regex.Replace(File.ReadAllText(Path.Combine([dir!, .. path])), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
