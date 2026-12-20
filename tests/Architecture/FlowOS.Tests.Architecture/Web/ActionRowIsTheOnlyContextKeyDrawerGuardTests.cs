// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// D52-K1 (#9394): every place with actions draws it as ONE row of round keys, and that row is <c>ActionRow</c> — in the phone's dock and in the foot of a panel. A surface hands the dock
/// its keys (a <c>DockContext</c>), never markup; so no component but <c>ActionRow</c> may draw a context key, and the old text-key shapes (the <c>dk-act</c> button, a <c>data-dock-role</c>
/// attribute, a <c>fpa-key</c> button) may not come back. The guard fails when one does; it is not a baseline, because after layers 1–3 there is nothing left to ratchet.
/// </summary>
public sealed class ActionRowIsTheOnlyContextKeyDrawerGuardTests
{
    private const string Row = "src/Web/FlowOS.Web.UI/Components/Shared/ActionRow.razor";

    // A key DRAWN as markup: the button carrying the old key classes, or the attribute only the row writes.
    private static readonly Regex DrawnKey = new(@"class\s*=\s*""[^""]*\b(?:dk-act|fpa-key)\b|data-dock-role\s*=", RegexOptions.Compiled);

    private static readonly Regex BlockComments = new(@"@\*.*?\*@|<!--.*?-->", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly string Root = FindRepoRoot();

    [Fact]
    public void NoComponentButTheRow_DrawsAContextKey()
    {
        var offenders = Directory.EnumerateFiles(Path.Combine(Root, "src", "Web", "FlowOS.Web"), "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(f => (Path: Relative(f), Text: BlockComments.Replace(File.ReadAllText(f), string.Empty)))
            .Where(f => f.Path != Row && DrawnKey.IsMatch(f.Text))
            .Select(f => f.Path)
            .ToList();

        Assert.True(offenders.Count == 0,
            $"A context key is drawn by ActionRow only (D52-K1, #9394) — hand the dock a DockContext with Keys, not markup. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TheDockAndThePanelFoot_DrawTheirKeysThroughTheRow()
    {
        foreach (var file in new[] { "src/Web/FlowOS.Web/Components/Shared/FlowDock.razor", "src/Web/FlowOS.Web.UI/Components/Shared/FlowPanelActions.razor" })
        {
            var text = BlockComments.Replace(File.ReadAllText(Path.Combine(Root, file)), string.Empty);
            Assert.Contains("<ActionRow", text);
        }
    }

    [Fact]
    public void TheKeyCell_AnswersNothingToAPress_TheCircleDoes()
    {
        // app.css presses every button (a tone plane and a 1 px shift); a key is a glyph, so ActionRow must undo that on the CELL and keep the press on the circle (owner 03.11, #9394).
        var css = File.ReadAllText(Path.Combine(Root, "src/Web/FlowOS.Web.UI/Components/Shared/ActionRow.razor.css"));
        var cell = Regex.Match(css, @"\.ar-key:active:not\(:disabled\)\s*\{([^}]*)\}");
        Assert.True(cell.Success, "ActionRow.razor.css has no `.ar-key:active:not(:disabled)` rule — the global button press would fill the whole cell");
        Assert.Matches(@"background-color:\s*transparent", cell.Groups[1].Value);
        Assert.Matches(@"translate:\s*none", cell.Groups[1].Value);
        Assert.Matches(@"\.ar-key:active:not\(:disabled\)\s+\.ar-circle\s*\{[^}]*--glyph-press", css);
    }

    [Fact]
    public void TheScan_CanAnswerNo_AndCanAnswerYes()
    {
        Assert.Matches(DrawnKey, "<button type=\"button\" class=\"dk-act dk-act--save\">");
        Assert.Matches(DrawnKey, "<button class=\"fpa-key\">");
        Assert.Matches(DrawnKey, "<button data-dock-role=\"x\">");
        Assert.DoesNotMatch(DrawnKey, "<ActionRow Keys=\"keys\" ButtonClass=\"dk-act\" />");
        Assert.DoesNotMatch(DrawnKey, "<span class=\"ar-key\">Save</span>");
    }

    private static string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        return dir ?? throw new InvalidOperationException("FlowOS.sln not found above the test binaries");
    }
}
