// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K5d (owner 07.11): the phone's dock has NO plate, anywhere — keys on the page with the fade under them, in a wizard, in the contextual mode (`has-context`, `dock-wrap--panel-acts`) and on every page. The glass pill (fill, frame,
// shadow, blur) is what a wider screen keeps; the rail's plate is D52-K4. The rule is a media block of its own, so what it must hold is read there — and the pill itself is read in the base rule as the control, because «no plate
// below 768» passes just as well when the pill never existed.
public sealed class PhoneDockNoPlateCssGuardTests
{
    private static readonly string Css = StripComments(ReadText("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowDock.razor.css"));

    private static readonly string[] PlateProperties = ["background: transparent", "backdrop-filter: none", "-webkit-backdrop-filter: none", "border: 0", "box-shadow: none"];

    [Fact]
    public void TheContextualDockOfAPhone_DrawsNoPlate()
    {
        var phone = Regex.Matches(Css, @"@media \(max-width: 767px\)\s*\{\s*\.dock\.dock--keys\s*\{([^{}]*)\}\s*\}", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value)
            .ToList();

        Assert.NotEmpty(phone);
        foreach (var property in PlateProperties)
            Assert.Contains(phone, block => block.Contains(property, StringComparison.Ordinal));
    }

    [Fact]
    public void TheControl_TheWiderScreenStillHasThePill_SoTheRuleAboveRemovesSomething()
    {
        var pill = Regex.Match(Css, @"(?<![\w-])\.dock\s*\{([^{}]*)\}").Groups[1].Value;

        Assert.Contains("background: var(--dock)", pill);
        Assert.Contains("backdrop-filter: var(--glass-blur)", pill);
        Assert.Contains("border: 1px solid var(--glass-border)", pill);
        Assert.Contains("box-shadow: var(--glass-shadow)", pill);
    }

    private static string StripComments(string css) => Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string ReadText(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine([dir!, .. path]));
    }
}
