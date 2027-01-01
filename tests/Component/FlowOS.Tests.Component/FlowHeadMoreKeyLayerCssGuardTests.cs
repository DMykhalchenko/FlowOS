// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #14060 — the page's «⋯» key was lifted to z-index 28 at all times, so it floated over the detail sheet of the same page (FlowMasterDetail, z-index 20). It needs the lift only over its own scrim, while its menu is open.
public sealed class FlowHeadMoreKeyLayerCssGuardTests
{
    private static readonly string Css = Read("FlowHeadActions.razor.css");

    [Fact]
    public void TheClosedKey_StaysInThePage_BelowItsDetailSheet()
        => Assert.DoesNotContain("z-index", Body(Css, ".fhc-more"));

    [Fact]
    public void TheOpenKey_StandsAboveItsOwnScrim()
        => Assert.True(Layer(Body(Css, ".fhc-more--open")) > Layer(Body(Css, ".fhc-scrim")));

    private static int Layer(string body)
        => int.Parse(Regex.Match(body, @"z-index:\s*(\d+)").Groups[1].Value, CultureInfo.InvariantCulture);

    private static string Body(string css, string selector)
    {
        var rules = Regex.Matches(css, $@"(?m)^{Regex.Escape(selector)} \{{(?<body>[^}}]*)\}}");
        Assert.NotEmpty(rules);
        return string.Concat(rules.Select(r => r.Groups["body"].Value));
    }

    private static string Read(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "src", "Web", "FlowOS.Web.UI", "Components", "Shared", file));
    }
}
