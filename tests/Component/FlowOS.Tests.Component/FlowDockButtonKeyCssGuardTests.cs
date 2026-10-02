using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #6876 — the sheet's «Закрити» key is a <button> but only «Меню» had the UA button-chrome reset, so the
// default `outset` border drew a lit top/left outline on it in the dark theme. Every dock key that is a
// <button> must be listed in the reset rule; this reads the CSS source so a new button key cannot skip it.
public sealed class FlowDockButtonKeyCssGuardTests
{
    [Theory]
    [InlineData(".dk-key--menu")]
    [InlineData(".dk-key--sheet-close")]
    public void ButtonDockKey_IsInTheUaChromeReset(string selector)
    {
        var css = ReadCss();

        var rule = Regex.Matches(css, @"(?<sel>[^{}]+)\{(?<body>[^}]*)\}")
            .Select(m => (Sel: m.Groups["sel"].Value, Body: m.Groups["body"].Value))
            .FirstOrDefault(r => r.Body.Contains("border: none", StringComparison.Ordinal)
                && Regex.IsMatch(r.Sel, Regex.Escape(selector) + @"(?![\w-]|:)"));

        Assert.True(rule.Sel is not null, $"{selector} is not in a rule that resets the UA button border (#6876).");
    }

    private static string ReadCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web",
            "Components", "Shared", "FlowDock.razor.css");
        Assert.True(File.Exists(path), $"FlowDock.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
