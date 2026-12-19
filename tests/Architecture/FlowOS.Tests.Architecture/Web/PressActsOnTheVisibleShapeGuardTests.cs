// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #9435 (owner 03.11, component-canon §1 «Press»): a press acts on the VISIBLE shape. The global press rule in <c>app.css</c> paints no plane, and a control with no drawn shape (a dock key, a rail key, a header
/// icon, an account-menu item, a filter key) sets no <c>--state-press</c> on its <c>:active</c>: it would show a grey rectangle under its icon. A list row keeps its tone — those are not named here.
/// </summary>
public sealed class PressActsOnTheVisibleShapeGuardTests
{
    private static readonly string Root = FindRepoRoot();

    private static readonly string[] ShapelessKeys = [".dk-key", ".dk-act", ".frl-key", ".adk", ".fam-trigger", ".flow-hact", ".ppl-filter-key"];

    [Fact]
    public void TheGlobalPressRule_PaintsNoPlane()
    {
        var css = File.ReadAllText(Path.Combine(Root, "src/Web/FlowOS.Web.UI/wwwroot/css/app.css"));
        var rule = Regex.Match(css, @"button:not\(:disabled\):active,\s*summary:active,[^{]*\{([^}]*)\}");
        Assert.True(rule.Success, "the global press rule of app.css moved or was renamed");
        Assert.DoesNotContain("background", rule.Groups[1].Value);
        Assert.Contains("translate:", rule.Groups[1].Value);
        Assert.Matches(@"html\s*\{[^}]*-webkit-tap-highlight-color:\s*transparent", css);
    }

    [Fact]
    public void AControlWithNoDrawnShape_SetsNoPressPlane()
    {
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "src", "Web", "FlowOS.Web"), "*.css", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var css = Regex.Replace(File.ReadAllText(file), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
            foreach (Match m in Regex.Matches(css, @"([^{}]+)\{([^{}]*)\}"))
            {
                var selector = m.Groups[1].Value.Trim();
                if (!selector.Contains(":active") || !m.Groups[2].Value.Contains("--state-press"))
                    continue;
                if (ShapelessKeys.Any(k => Regex.IsMatch(selector, Regex.Escape(k) + @"(?![\w-])")))
                    offenders.Add($"{Path.GetFileName(file)}: {selector}");
            }
        }

        Assert.True(offenders.Count == 0, $"A control with no drawn shape draws no press plane (#9435). Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TheScan_CanAnswerYes()
    {
        var m = Regex.Match(".frl-key:active { background: var(--state-press); }", @"([^{}]+)\{([^{}]*)\}");
        Assert.Contains("--state-press", m.Groups[2].Value);
        Assert.Matches(Regex.Escape(".frl-key") + @"(?![\w-])", m.Groups[1].Value);
        Assert.DoesNotMatch(Regex.Escape(".dk-key") + @"(?![\w-])", ".dk-key--lit:active");
    }

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        return dir ?? throw new InvalidOperationException("FlowOS.sln not found above the test binaries");
    }
}
