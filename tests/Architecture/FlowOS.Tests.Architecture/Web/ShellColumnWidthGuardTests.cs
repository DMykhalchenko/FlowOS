// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #8111 — the page column is exactly as wide as the viewport. `.flow-main` is a grid, and an implicit `auto` column is
/// sized to the min-content of its widest descendant: the feed ring's track is three 140px cells, wider than a phone, so
/// the column — and `.flow-content`, `.me-shell` and every block inside — came out 405.6px in a 390px viewport, clipped
/// on the right, and a row lost its 16px margin (measured live on /me/feed; with the declaration below every one of them
/// is 390). `min-width: 0` on the grid item alone is not the fix, so the declaration is on the container.
///
/// Reads the declaration out of the RULE BLOCK of `.flow-main`, not out of the file, because the same text under another
/// selector would satisfy a flat search while leaving the shell unprotected.
/// </summary>
public sealed class ShellColumnWidthGuardTests
{
    private const string AppCss = "src/Web/FlowOS.Web.UI/wwwroot/css/app.css";
    private const string Declaration = "grid-template-columns: minmax(0, 1fr)";

    [Fact]
    public void TheShellGrid_PinsItsColumnToTheContainer()
    {
        var block = RuleBlock(AppCss, ".flow-main");

        Assert.True(
            block.Contains(Declaration, StringComparison.Ordinal),
            $"`.flow-main` in {AppCss} is a grid with an implicit `auto` column but its rule block has no `{Declaration}` — the widest descendant (the feed ring's track) would size every page past the viewport (#8111).");
    }

    /// <summary>The control for the test above: it must be able to say NO, or "the shell has the rule" is untested.</summary>
    [Fact]
    public void TheBlockReader_FindsABlockThatLacksTheDeclaration()
    {
        // `.flow-header` is a real rule of app.css that is not the shell grid and carries no such declaration.
        var block = RuleBlock(AppCss, ".flow-header");

        Assert.False(block.Contains(Declaration, StringComparison.Ordinal));
        Assert.True(block.Length > 0, "the reader returned an empty block, so the assertion above proved nothing");
    }

    private static string RuleBlock(string relativePath, string selector)
    {
        var css = File.ReadAllText(Path.Combine(RepoRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar)));
        css = Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var match = Regex.Match(css, @"(?:^|\})\s*" + Regex.Escape(selector) + @"\s*\{(?<body>[^{}]*)\}", RegexOptions.Multiline);
        Assert.True(match.Success, $"no rule with the selector `{selector}` in {relativePath} — the guard cannot read what it asserts on.");
        return match.Groups["body"].Value;
    }

    private static string RepoRoot()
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
