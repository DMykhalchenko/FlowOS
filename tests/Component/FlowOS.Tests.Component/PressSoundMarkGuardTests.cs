// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X31: the press click plays by a mark (--flow-press: 1 in the stylesheet), not by a class list in the script, and a key family with no mark fails the build. «Some keys click, some do not» came from
// fifteen page-scoped families (.sd-key, .sb-key, …) that the script's own list never named.
public sealed partial class PressSoundMarkGuardTests
{
    private static readonly string Root = FindRoot();
    private static readonly string Script = File.ReadAllText(Path.Combine(Root, "src", "Web", "FlowOS.Web", "wwwroot", "js", "press-sound.js"));
    private static readonly string AppCss = File.ReadAllText(Path.Combine(Root, "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css"));

    [GeneratedRegex(@"\.([a-z0-9]+(?:-[a-z0-9]+)*-key)(?![A-Za-z0-9_])")]
    private static partial Regex KeyClass();

    private static string Registry()
    {
        var start = AppCss.IndexOf("/* D52-X31", StringComparison.Ordinal);
        Assert.True(start >= 0, "app.css lost the D52-X31 mark registry");
        return AppCss[start..];
    }

    [Fact]
    public void TheScript_PlaysByTheMark_NotByAListOfClasses()
    {
        Assert.Contains("getPropertyValue('--flow-press').trim() === '1'", Script);
        Assert.DoesNotContain("closest(", Script);
        Assert.DoesNotContain("FLOWOS_PRESS_TARGETS", Script);
    }

    [Fact]
    public void EveryKeyFamilyOfEveryStylesheet_IsMarked()
    {
        var registry = Registry();
        var marked = KeyClass().Matches(registry).Select(m => m.Groups[1].Value).ToHashSet();
        var stylesheets = Directory.EnumerateFiles(Path.Combine(Root, "src", "Web", "FlowOS.Web"), "*.css", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));
        var unmarked = stylesheets
            .SelectMany(f => KeyClass().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .Where(c => !marked.Contains(c))
            .Distinct()
            .Order()
            .ToList();

        Assert.True(unmarked.Count == 0, $"Add these key families to the --flow-press registry at the end of app.css (D52-X31): {string.Join(", ", unmarked)}");
    }

    [Fact]
    public void TextButtonsAndPlainLinks_AreNotMarked()
    {
        var registry = Registry();
        Assert.Contains(":not(.lp-btn):not([class*='flow-btn'])", registry);
        Assert.DoesNotMatch(@"\.flow-btn[a-z-]*\s*[,)]", registry);
        Assert.Contains("inherits: false", registry);
    }

    private static string FindRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }
}
