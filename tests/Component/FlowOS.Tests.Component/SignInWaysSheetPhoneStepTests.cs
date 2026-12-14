// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// D52-X95 (#12891, boards SeekFormGuestPhone and SeekFormGuestCode): the «Телефон» way of a «Шукаю» form's sheet is a step in the sheet, not a link to the sign-in page.
public sealed class SignInWaysSheetPhoneStepTests : FlowOSTestContext
{
    public SignInWaysSheetPhoneStepTests() =>
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

    private IRenderedComponent<SignInWaysSheet> Render(string? step = null, string? error = null, bool inSheet = true) =>
        Render<SignInWaysSheet>(p => p
            .Add(x => x.ReturnUrl, "/s/demo/%D1%88%D1%83%D0%BA%D0%B0%D1%8E")
            .Add(x => x.ShowPhone, true)
            .Add(x => x.OthersFolded, true)
            .Add(x => x.PhoneInSheet, inSheet)
            .Add(x => x.PhoneStep, step)
            .Add(x => x.PhoneError, error)
            .Add(x => x.PhoneKey, "+380671234567")
            .Add(x => x.ResendSecondsLeft, 42));

    [Fact]
    public void ThePhoneWay_OpensTheNameAndNumberStep_InTheSheet()
    {
        var cut = Render();

        Assert.Empty(cut.FindAll("a[href^='/account/sign-in?step=phone']"));
        cut.Find("[data-testid=ws-phone-row]").Click();

        var form = cut.Find("form[action='/account/sign-in/phone']");
        Assert.Equal("/s/demo/%D1%88%D1%83%D0%BA%D0%B0%D1%8E", form.QuerySelector("input[name=ReturnUrl]")!.GetAttribute("value"));
        Assert.NotNull(form.QuerySelector("input[name=DisplayName]"));
        Assert.NotNull(form.QuerySelector("input[name=PhoneNumber]"));
    }

    [Fact]
    public void WithoutTheFlag_ThePhoneWay_StaysALinkToTheSignInPage() =>
        Assert.Single(Render(inSheet: false).FindAll("a[href^='/account/sign-in?step=phone']"));

    [Fact]
    public void TheCodeStep_PostsTheCode_ToTheDoor_ShowsAMaskedNumber_AndTheWait()
    {
        var cut = Render(step: "code");

        Assert.NotNull(cut.Find("form[action='/account/sign-in/phone/confirm'] input[name=Code]"));
        Assert.Contains("•••", cut.Markup);
        Assert.DoesNotContain("+380671234567", cut.Markup);
        var resend = cut.Find("form[action='/account/sign-in/phone/resend']");
        Assert.Contains("0:42", resend.TextContent);
        // sign-in-resend.js finds the form by this id, ticks `data-remaining` down and opens the key; without them the key stays disabled for good.
        Assert.Equal("auth-resend", resend.Id);
        Assert.Equal("42", resend.GetAttribute("data-remaining"));
        Assert.NotNull(resend.QuerySelector("[data-resend-wait]"));
    }

    [Fact]
    public void ADoorError_IsSaidInTheStep()
    {
        var cut = Render(step: "phone", error: "display_name_required");

        Assert.NotEmpty(cut.Find("[data-testid=ws-phone-error]").TextContent);
    }
}
