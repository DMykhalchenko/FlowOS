// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared.Settings;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K12 (board SettingsInterface): «Інтерфейс» has one row, «Звук натискань», a switch. The setting lives on the page (press-sound.js) and in the account; the row reads it from the page and writes it through the script.
public sealed class InterfaceSettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void TheRow_ReadsTheSettingFromThePage_AndShowsItOn()
    {
        JSInterop.Setup<bool>("flowosPressSound.isOn").SetResult(true);
        JSInterop.Setup<bool>("flowosSounds.isOn").SetResult(true);

        var cut = Render<InterfaceSettingsBody>();

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("[data-testid=press-sound-switch]").GetAttribute("aria-checked")));
        Assert.Contains("Click sound", cut.Markup);
    }

    [Fact]
    public void AnAccountThatTurnedItOff_SeesTheSwitchOff()
    {
        JSInterop.Setup<bool>("flowosPressSound.isOn").SetResult(false);
        JSInterop.Setup<bool>("flowosSounds.isOn").SetResult(true);

        var cut = Render<InterfaceSettingsBody>();

        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find("[data-testid=press-sound-switch]").GetAttribute("aria-checked")));
    }

    [Fact]
    public void TurningItOff_TellsThePage_WithOff_AndTheSwitchFollows()
    {
        JSInterop.Setup<bool>("flowosPressSound.isOn").SetResult(true);
        JSInterop.Setup<bool>("flowosSounds.isOn").SetResult(true);
        var set = JSInterop.Setup<bool>("flowosPressSound.set", false);
        set.SetResult(true);
        var cut = Render<InterfaceSettingsBody>();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("[data-testid=press-sound-switch]").GetAttribute("aria-checked")));

        cut.Find("[data-testid=press-sound-switch]").Click();

        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find("[data-testid=press-sound-switch]").GetAttribute("aria-checked")));
        Assert.Single(JSInterop.Invocations, i => i.Identifier == "flowosPressSound.set" && Equals(i.Arguments[0], false));
    }

    [Fact]
    public void TheSecondRow_ReadsTheNotificationSoundFromThePage_AndShowsItOn()
    {
        JSInterop.Setup<bool>("flowosPressSound.isOn").SetResult(true);
        JSInterop.Setup<bool>("flowosSounds.isOn").SetResult(true);

        var cut = Render<InterfaceSettingsBody>();

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("[data-testid=notify-sound-switch]").GetAttribute("aria-checked")));
        Assert.Contains("Notification sound", cut.Markup);
    }

    [Fact]
    public void AnAccountThatTurnedTheNotificationSoundOff_SeesItsSwitchOff_AndTheClickSwitchUntouched()
    {
        JSInterop.Setup<bool>("flowosPressSound.isOn").SetResult(true);
        JSInterop.Setup<bool>("flowosSounds.isOn").SetResult(false);

        var cut = Render<InterfaceSettingsBody>();

        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find("[data-testid=notify-sound-switch]").GetAttribute("aria-checked")));
        Assert.Equal("true", cut.Find("[data-testid=press-sound-switch]").GetAttribute("aria-checked"));
    }

    [Fact]
    public void TurningTheNotificationSoundOff_TellsThePage_WithOff_AndLeavesTheClickAlone()
    {
        JSInterop.Setup<bool>("flowosPressSound.isOn").SetResult(true);
        JSInterop.Setup<bool>("flowosSounds.isOn").SetResult(true);
        JSInterop.Setup<bool>("flowosSounds.set", false).SetResult(true);
        var cut = Render<InterfaceSettingsBody>();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("[data-testid=notify-sound-switch]").GetAttribute("aria-checked")));

        cut.Find("[data-testid=notify-sound-switch]").Click();

        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find("[data-testid=notify-sound-switch]").GetAttribute("aria-checked")));
        Assert.Single(JSInterop.Invocations, i => i.Identifier == "flowosSounds.set" && Equals(i.Arguments[0], false));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "flowosPressSound.set");
    }
}
