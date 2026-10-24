// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D41-S2/S3: hover and press of a feed row are the --state-* plane, which lightens on the dark theme. --key-press is a black plane there (rgba(0,0,0,.22)) and read as a dark slab
// on staging, against DeskActual. A stylesheet guard, because the dark/light direction is a measured pixel claim and a source guard stops the row going back to --key-press.
public sealed class FlowClassRowStateTokensCssGuardTests
{
    [Fact]
    public void ClassRow_HoverAndPress_UseTheStateTokens_NotKeyPress()
    {
        var row = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowClassRow.razor.css");
        var theme = ReadCss("src", "Web", "FlowOS.Web", "wwwroot", "css", "radzen-theme.css");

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
            .Where(r => (r.Sel.Contains(":hover") || r.Sel.Contains(":active")) && r.Body.Contains("var(--key-press"))
            .Select(r => $"{r.File}: {r.Sel}")
            .ToList();

        Assert.True(offenders.Count == 0, $"Hover and press use --state-hover / --state-press (D41-S2/S3); --key-press is a black plane on the dark theme. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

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
