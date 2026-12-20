// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K12 (owner 07.11): the keys, the K7/K10 pills, the switch and the stepper spring on press — `scale` .94 in 70 ms, back on --ease-pop in 220 ms — through the `scale` property (never `transform`, which a component
// already uses), and the spring is gone under prefers-reduced-motion. The pixels are measured in a browser; this holds the stylesheet.
public sealed class PressSpringCssGuardTests
{
    private static readonly string App = Read("src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css");
    private static readonly string Theme = Read("src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css");

    [Fact]
    public void ThePressTokens_AreTheOwnersNumbers()
    {
        Assert.Contains("--ease-pop: cubic-bezier(.34, 1.56, .64, 1)", Theme);
        Assert.Contains("--dur-pop-in:  70ms", Theme);
        Assert.Contains("--dur-pop-out: 220ms", Theme);
    }

    [Fact]
    public void APressedKey_ScalesThroughTheScaleProperty_ToPointNineFour()
    {
        var pressed = Regex.Match(App, @"\.flow-switch:active \.flow-switch__track\) \{([^{}]*)\}").Groups[1].Value;

        Assert.Contains("scale: .94", pressed);
        Assert.Contains("var(--dur-pop-in)", pressed);
        Assert.DoesNotContain("transform", pressed);
    }

    [Theory]
    [InlineData(".ar-key:not(:disabled):active .ar-circle")]
    [InlineData(".dk-key:not(:disabled):active .dk-circle")]
    [InlineData(".fha-cell:active .fha-key")]
    [InlineData(".dka-key:not(:disabled):active")]
    [InlineData(".flow-stepper__key:not(:disabled):active")]
    [InlineData(".seg-item:not(:disabled):active")]
    [InlineData(".flow-switch:active .flow-switch__track")]
    public void EveryKindOfKey_IsInThePressedRule(string selector) => Assert.Contains(selector, App);

    [Theory]
    [InlineData("ActionRow.razor.css")]
    [InlineData("FlowSwitch.razor.css")]
    [InlineData("FlowDock.razor.css")]
    [InlineData("FlowSegmented.razor.css")]
    public void AComponentWithItsOwnTransitionList_NamesTheSpringInIt(string file)
    {
        var css = Read("src", "Web", file == "FlowSwitch.razor.css" ? "FlowOS.Web.UI" : "FlowOS.Web", "Components", "Shared", file);

        Assert.Contains("scale var(--dur-pop-out) var(--ease-pop)", css);
    }

    [Fact]
    public void TheSpringBack_IsRemovedUnderReducedMotion_ButThePressStays()
    {
        var reduced = Regex.Match(App, @"@media \(prefers-reduced-motion: reduce\) \{\s*:where\(\.fha-cell[^}]*\}[^}]*\}[^}]*\}", RegexOptions.Singleline).Value;

        Assert.Contains("transition: none", reduced);
        Assert.Contains(".ar-circle, .dk-circle, .flow-switch__track, .seg-item) { transition: none; }", reduced);
        Assert.DoesNotContain("scale: 1", reduced);
    }

    private static string Read(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(WebSources.Resolve(Path.Combine([dir!, .. path])));
    }
}
