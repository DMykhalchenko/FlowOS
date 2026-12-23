// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages.Platform.Studios;
using FlowOS.Web.Components.Pages.Platform.Users;
using FlowOS.Web.Platform;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #7652 layer 2 (D45-V3; board PlatformReasonMissing): the confirm key of an operator sheet that asks for a reason is always active — pressed
// with the reason missing or short it sends nothing, the error stands under the reason field (icon and words) and the field is marked invalid.
public sealed class PlatformReasonSheetsTests : FlowOSTestContext
{
    [Fact]
    public void TelegramRevoke_KeyIsActive_AndPressedWithoutAReasonSendsNothingAndShowsTheError()
    {
        string? sent = null;
        var cut = Render<TelegramBindingRevokeSheet>(p => p.Add(c => c.OnConfirm, EventCallback.Factory.Create<string>(this, r => sent = r)));

        Assert.False(cut.Find("button.tbrs-primary").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".ffe"));
        Assert.Equal("false", cut.Find("input.tbrs-fld-in").GetAttribute("aria-invalid"));

        cut.Find("button.tbrs-primary").Click();

        Assert.Null(sent);
        Assert.Single(cut.FindAll(".ffe"));
        Assert.Equal("true", cut.Find("input.tbrs-fld-in").GetAttribute("aria-invalid"));
        Assert.Contains("tbrs-reason-err", cut.Find("input.tbrs-fld-in").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void TelegramRevoke_AShortReason_StillShowsTheErrorAndSendsNothing_AndAGoodOneSendsItTrimmed()
    {
        string? sent = null;
        var cut = Render<TelegramBindingRevokeSheet>(p => p.Add(c => c.OnConfirm, EventCallback.Factory.Create<string>(this, r => sent = r)));

        cut.Find("input.tbrs-fld-in").Input("no");
        cut.Find("button.tbrs-primary").Click();

        Assert.Null(sent);
        Assert.Single(cut.FindAll(".ffe"));

        cut.Find("input.tbrs-fld-in").Input("  the number was lost, confirmed by phone  ");
        cut.Find("button.tbrs-primary").Click();

        Assert.Equal("the number was lost, confirmed by phone", sent);
    }

    [Fact]
    public void TelegramRevoke_WhileBusy_TheKeyIsInactive()
    {
        var cut = Render<TelegramBindingRevokeSheet>(p => p.Add(c => c.Busy, true));

        Assert.True(cut.Find("button.tbrs-primary").HasAttribute("disabled"));
    }

    [Fact]
    public void MergeAccounts_PressedWithoutAReason_ShowsTheErrorUnderTheField()
    {
        string? sent = null;
        var cut = Render<MergeAccountsSheet>(p => p.Add(c => c.OnConfirm, EventCallback.Factory.Create<string>(this, r => sent = r)));

        Assert.False(cut.Find("button.mas-primary").HasAttribute("disabled"));
        cut.Find("button.mas-primary").Click();

        Assert.Null(sent);
        Assert.Single(cut.FindAll(".ffe"));
        Assert.Equal("true", cut.Find("input.mas-fld-in").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void StudioStatus_PressedWithoutAReason_ShowsTheError_AndTheNameFieldAskedOnlyForADeactivation()
    {
        string? sent = "unset";
        var cut = Render<StudioStatusSheet>(p => p
            .Add(c => c.Action, StudioStatusAction.Deactivate)
            .Add(c => c.StudioName, "Yoga Room")
            .Add(c => c.OnConfirm, EventCallback.Factory.Create<string?>(this, r => sent = r)));

        Assert.False(cut.Find("button.ss-primary").HasAttribute("disabled"));
        cut.Find("button.ss-primary").Click();

        Assert.Equal("unset", sent);
        Assert.NotEmpty(cut.FindAll(".ss-err"));
        Assert.Equal("true", cut.Find("#ss-reason").GetAttribute("aria-invalid"));

        cut.Find("#ss-reason").Input("the owner asked us to close it");
        cut.Find("button.ss-primary").Click();

        Assert.Equal("unset", sent); // the name has not been typed yet
        Assert.Equal("true", cut.Find("#ss-name").GetAttribute("aria-invalid"));

        cut.Find("#ss-name").Input("yoga room");
        cut.Find("button.ss-primary").Click();

        Assert.Equal("the owner asked us to close it", sent);
    }
}
