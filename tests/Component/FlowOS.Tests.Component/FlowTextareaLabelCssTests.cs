// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #8905 — the resting label of a FlowTextarea is the field's prompt, and a prompt can be a sentence («Напишіть декілька речень про себе…»). With `white-space: nowrap` and no right
// edge it ran past the field at 800 and 900 px (measured in headless Chrome on this CSS: 34 / 84 / 134 px past a 380 / 330 / 280 px field; none after). bUnit has no layout, so this pins the
// two declarations that decide it: the resting rule is bounded on the right and wraps, and only the floated caption stays on one line.
public sealed class FlowTextareaLabelCssTests
{
    [Fact]
    public void TheRestingLabel_IsBoundedOnTheRight_AndWraps()
    {
        var resting = Rule(@"\.lfa-label");

        Assert.Equal("0", Declaration(resting, "right"));
        Assert.Equal("normal", Declaration(resting, "white-space"));
    }

    [Fact]
    public void TheFloatedCaption_StaysOnOneLine_AndIsCutWithAnEllipsis()
    {
        var floated = Rule(@"\.lfa-input:focus ~ \.lfa-label,\s*\.lfa-input:not\(:placeholder-shown\) ~ \.lfa-label");

        Assert.Equal("nowrap", Declaration(floated, "white-space"));
        Assert.Equal("ellipsis", Declaration(floated, "text-overflow"));
    }

    private static string Declaration(string ruleBody, string property)
    {
        var m = Regex.Match(ruleBody, @"(?<![\w-])" + property + @"\s*:\s*(?<v>[^;]+);");
        Assert.True(m.Success, $"'{property}' not found in rule");
        return m.Groups["v"].Value.Trim();
    }

    private static string Rule(string selectorPattern)
    {
        var m = Regex.Match(ReadCss(), @"(?m)^" + selectorPattern + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found in FlowTextarea.razor.css");
        return m.Groups["body"].Value;
    }

    private static string ReadCss()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowTextarea.razor.css"));
    }
}
