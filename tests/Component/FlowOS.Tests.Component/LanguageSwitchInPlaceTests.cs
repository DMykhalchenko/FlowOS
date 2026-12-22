using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Shell;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// net11 Л3 — the language switchers post a form on the web and, where the host registers an ILanguageSwitch (the native shell), make the choice on the spot.
public sealed class LanguageSwitchInPlaceTests : FlowOSTestContext
{
    private sealed class RecordingSwitch : ILanguageSwitch
    {
        public List<string> Chosen { get; } = [];

        public Task SwitchAsync(string culture)
        {
            Chosen.Add(culture);
            return Task.CompletedTask;
        }
    }

    private RecordingSwitch UseSwitch()
    {
        var target = new RecordingSwitch();
        Services.AddSingleton<ILanguageSwitch>(target);
        return target;
    }

    [Fact]
    public void TheOneButtonSwitcher_TellsTheHostTheNextLanguage_AndKeepsItsForm()
    {
        var target = UseSwitch();
        var cut = Render<FlowLanguageSwitcher>();

        var button = cut.Find("button.flow-lang-cycle");
        var next = button.GetAttribute("value") ?? string.Empty;
        button.Click();

        Assert.Equal([next], target.Chosen);
        Assert.Equal("/culture/set", cut.Find("form").GetAttribute("action"));
        Assert.Contains("preventdefault", button.OuterHtml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheSeparatedSwitcher_TellsTheHostTheChosenLanguage()
    {
        var target = UseSwitch();
        var cut = Render<FlowLanguageSwitcher>(p => p.Add(c => c.Separated, true));

        cut.Find("button[value=en]").Click();

        Assert.Equal(["en"], target.Chosen);
    }

    [Fact]
    public void TheSegmentedSettingsRow_TellsTheHostTheChosenLanguage()
    {
        JSInterop.Setup<string>("flowosTheme.getMode").SetResult("light");
        var target = UseSwitch();
        var cut = Render<AppearanceSettingsBody>(p => p.Add(c => c.Segmented, true));

        cut.Find("button[name=culture][value=en]").Click();

        Assert.Equal(["en"], target.Chosen);
    }

    [Fact]
    public void OnTheWeb_NothingIsRegistered_AndTheFormIsLeftToPost()
    {
        var cut = Render<FlowLanguageSwitcher>(p => p.Add(c => c.Separated, true));

        var button = cut.Find("button[value=en]");

        Assert.DoesNotContain("preventdefault", button.OuterHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("blazor:onclick", button.OuterHtml, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("/culture/set", cut.Find("form").GetAttribute("action"));
    }
}
