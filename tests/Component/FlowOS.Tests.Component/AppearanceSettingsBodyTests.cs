using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using Xunit;

namespace FlowOS.Tests.Component;

// #2609 — Вигляд returns to the settings ring (reverses #2132's "moves out of settings entirely,
// into the header" for this one category). Instant-apply line-rows, no Save — the twin of every
// other settings body, except the row's action slot holds the live control itself.
public sealed class AppearanceSettingsBodyTests : FlowOSTestContext
{
    public AppearanceSettingsBodyTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
    }

    [Fact]
    public void RendersThemeAndLanguageRows()
    {
        var cut = Render<AppearanceSettingsBody>();

        var rows = cut.FindAll(".apr-row");
        Assert.Equal(2, rows.Count);
        cut.FindComponent<FlowThemeSwitch>();
        cut.FindComponent<FlowLanguageSwitcher>();
    }
}
