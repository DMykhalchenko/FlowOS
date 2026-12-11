// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using Xunit;

namespace FlowOS.Tests.Component.Accessibility;

// #7522 (D31-P1, DEC-289 item 6) — axe-core (WCAG 2 A/AA) over the markup of the key screens: a new screen passes with 0 violations before it is handed over, and a failing rule fails the test with
// the rule id and the node. The audit sees the document structure — names, roles, labels, landmarks, language — that jsdom can compute; colour contrast needs a layout engine and the app's
// stylesheets, so it is held by the token guards (InkContrastGuardTests, IdentityAvatarContrastGuardTests) and by the live pass, not here. The theme is carried on <html data-theme>
// as the app does; the structure does not change with it, so each screen is audited under both.
public sealed class AxeAccessibilityTests : FlowOSTestContext
{
    public AxeAccessibilityTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        JSInterop.Setup<string>("flowosTheme.getMode").SetResult("light");
    }

    // The control, run first: the instrument has to be able to say «no». An image with no text alternative and a button with no name are the two oldest A-level failures; both must be reported by id,
    // with the node, or every «0 violations» below proves nothing.
    [Fact]
    public async Task TheAudit_ReportsAnImageWithNoAlt_AndAButtonWithNoName_ByRuleIdAndNode()
    {
        var result = await AxeAudit.RunAsync("<img src=\"x.png\"><button type=\"button\"></button>");

        Assert.Contains(result.Violations, v => v.Id == "image-alt" && v.Nodes.Any(n => n.Html.Contains("<img", StringComparison.Ordinal)));
        Assert.Contains(result.Violations, v => v.Id == "button-name" && v.Nodes.Any(n => n.Html.Contains("<button", StringComparison.Ordinal)));
        Assert.True(result.RulesRun >= 7, $"axe ran {result.RulesRun} rules — the audit is not looking at much");
        Assert.StartsWith("4.14.", result.AxeVersion, StringComparison.Ordinal);

        // What a failing test prints names the rule and the node.
        Assert.Contains("image-alt", result.Describe(), StringComparison.Ordinal);
        Assert.Contains("<img", result.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheAudit_PassesAPlainLabelledForm()
    {
        var result = await AxeAudit.RunAsync("<h1>Title</h1><form><label for=\"n\">Name</label><input id=\"n\" name=\"n\"><button type=\"submit\">Save</button></form>");

        Assert.True(result.Violations.Count == 0, result.Describe());
        Assert.True(result.RulesRun >= 7, $"axe ran {result.RulesRun} rules on the form — «0 violations» would mean nothing");
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task CookieConsent_HasNoAxeViolations(string theme)
    {
        var cut = Render<CookieConsent>();

        var result = await AxeAudit.RunAsync(cut.Markup, theme);

        Assert.True(result.Violations.Count == 0, "CookieConsent: " + result.Describe());
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task AppearanceSettings_HasNoAxeViolations(string theme)
    {
        var cut = Render<AppearanceSettingsBody>(p => p.Add(c => c.Segmented, true));

        var result = await AxeAudit.RunAsync(cut.Markup, theme);

        Assert.True(result.Violations.Count == 0, "AppearanceSettingsBody: " + result.Describe());
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task TheTitledEmptyState_HasNoAxeViolations(string theme)
    {
        var cut = Render<FlowEmptyState>(p => p
            .Add(c => c.Title, "Учнів ще немає")
            .Add(c => c.Message, "Тут будуть люди, які ходять саме до вас.")
            .Add(c => c.Steps, (IReadOnlyList<string>)new[] { "Записалися на ваше заняття", "Прийняли ваше запрошення" })
            .Add(c => c.ActionText, "Запросити учня")
            .Add(c => c.ActionHref, "/practitioner/students"));

        var result = await AxeAudit.RunAsync(cut.Markup, theme);

        Assert.True(result.Violations.Count == 0, "FlowEmptyState: " + result.Describe());
    }
}
