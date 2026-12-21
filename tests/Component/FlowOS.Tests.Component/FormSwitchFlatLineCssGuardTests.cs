// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K10d (owner 07.11; boards DeskWizard «Тривалість» / «Повтор», EventForm): a single choice INSIDE a form or a wizard step is the flat line choice — labels in a row, a 1 px `line` under the row, a 2 px `take` line
// under the chosen one, no frame, no fill, no shadow. The sunken K7 switch is for views. What is read here is the stylesheet and the wizard steps; the pixels are measured in a browser.
public sealed class FormSwitchFlatLineCssGuardTests
{
    private static readonly string Css = StripComments(ReadText("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowSegmented.razor.css"));

    [Fact]
    public void TheFormSwitch_IsARowOfLabels_WithAOnePixelLineUnderIt_AndNoFrameFillOrShadow()
    {
        var item = Regex.Match(Css, @"\.seg-filled \.seg-item\s*\{([^{}]*)\}").Groups[1].Value;

        Assert.Contains("border-bottom: 1px solid var(--line)", item);
        Assert.Contains("background: transparent", item);
        Assert.Contains("border-radius: 0", item);
        Assert.Contains("min-height: 44px", item);
        Assert.DoesNotContain("box-shadow", item);
        Assert.DoesNotContain("--take-lo", item);
    }

    [Fact]
    public void TheChosenLabel_HasATwoPixelTakeLine_AndTheTakeInk_AndTheLineKeepsTheHeightStill()
    {
        var item = Regex.Match(Css, @"\.seg-filled \.seg-item\s*\{([^{}]*)\}").Groups[1].Value;
        var on = Regex.Match(Css, @"\.seg-filled \.seg-item\.seg-on\s*\{([^{}]*)\}").Groups[1].Value;

        Assert.Contains("border-bottom: 2px solid var(--take)", on);
        Assert.Contains("color: var(--take-ink)", on);
        Assert.DoesNotContain("--take-lo", on);
        Assert.DoesNotContain("box-shadow", on);
        // The control: the unchosen label gives the line a pixel as padding, the chosen one takes it back — a choice moves nothing.
        Assert.Contains("padding: 0 8px 1px", item);
        Assert.Contains("padding-bottom: 0", on);
    }

    [Theory]
    [InlineData("EventWizardWhatStep.razor")]
    [InlineData("EventWizardWhenStep.razor")]
    [InlineData("EventWizardWhoStep.razor")]
    [InlineData("EventWizardWhereStep.razor")]
    public void EverySwitchOfAWizardStep_IsTheFormSwitch_NeverTheViewSwitch(string step)
    {
        var markup = ReadText("src", "Web", step == "EventWizardWhereStep.razor" ? "FlowOS.Web.UI" : "FlowOS.Web", "Components", "Pages", "Scheduling", step);
        var tags = Regex.Matches(markup, @"<FlowSegmented\b").Count;

        Assert.True(tags > 0, "the step has no FlowSegmented at all, so the guard would pass for the wrong reason");
        Assert.Equal(tags, Regex.Matches(markup, @"<FlowSegmented Filled=""true""").Count);
    }

    [Fact]
    public void TheTypeOfTheFirstStep_IsAChoiceRowInTheOneColumnFrame_AndTheLineChoiceInTheWideFrame()
    {
        var css = StripComments(ReadText("src", "Web", "FlowOS.Web", "Components", "Pages", "Scheduling", "EventWizardWhatStep.razor.css"));

        Assert.Matches(@"\.wzt-type-row\s*\{\s*display:\s*block;\s*\}", css);
        Assert.Matches(@"\.wzt-type-line\s*\{\s*display:\s*none;\s*\}", css);
        Assert.Matches(@"@container wizhost \(min-width: 1164px\)\s*\{\s*\.wzt-type-row\s*\{\s*display:\s*none;\s*\}\s*\.wzt-type-line\s*\{\s*display:\s*block;\s*\}\s*\}", css);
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
