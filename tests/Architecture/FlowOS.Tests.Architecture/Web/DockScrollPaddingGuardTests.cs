// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #7613 — D41-F2 (WCAG 2.4.11): the keyboard focus is never covered by the dock. The page scroller and every sheet are
/// the two containers the browser aligns a focused control against, and `scroll-padding-bottom: var(--dock-h)` on each is
/// what keeps that control ABOVE the dock. The container's own `padding-bottom` is not a substitute: it makes room at the
/// END of the content, while a control in the middle that the focus scrolls into view is aligned to the scrollport's edge,
/// which is under the dock (measured live: bottom 844 / 900 without the rule, clear of the dock with it).
///
/// The rule is one declaration in two places, so a guard is cheaper than a review comment. It reads the declaration out
/// of the RULE BLOCK of each selector rather than searching the file for the text, because the same text elsewhere would
/// satisfy a flat search while leaving the container unprotected.
/// </summary>
public sealed class DockScrollPaddingGuardTests
{
    private const string Declaration = "scroll-padding-bottom: var(--dock-h)";

    [Theory]
    [InlineData("src/Web/FlowOS.Web.UI/wwwroot/css/app.css", ".flow-content")]
    [InlineData("src/Web/FlowOS.Web.UI/Components/Shared/FlowSheetPanel.razor.css", ".fsh-sheet")]
    public void TheScrollContainer_ReservesTheDock_ForTheFocusItScrollsIntoView(string path, string selector)
    {
        var block = RuleBlock(path, selector);

        Assert.True(
            block.Contains(Declaration, StringComparison.Ordinal),
            $"`{selector}` in {path} is a scroll container but its rule block has no `{Declaration}` — a control the keyboard scrolls into view would land under the dock (D41-F2).");
    }

    /// <summary>The control for the theory above: it must be able to say NO, or "every container has the rule" is untested.</summary>
    [Fact]
    public void TheBlockReader_FindsABlockThatLacksTheDeclaration()
    {
        // `.flow-header` is a real rule of app.css that is not a scroll container and carries no such declaration.
        var block = RuleBlock("src/Web/FlowOS.Web.UI/wwwroot/css/app.css", ".flow-header");

        Assert.False(block.Contains(Declaration, StringComparison.Ordinal));
        Assert.True(block.Length > 0, "the reader returned an empty block, so the assertion above proved nothing");
    }

    private static string RuleBlock(string relativePath, string selector)
    {
        var css = File.ReadAllText(Path.Combine(RepoRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar)));
        css = Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        // The rule whose selector list is exactly this selector — `.flow-content:has(...)` and `.fsh-sheet.x` are other rules.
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
