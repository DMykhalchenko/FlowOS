using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #8433 — the zones of the account frame that the boards draw and #8430 left open: «‹ Назад» top-left on the
// pages whose boards (EmailSignIn, CheckMail) draw it, and no icon on the suspended-space screen (SpaceOff).
public sealed class AccountFrameZonesTests : FlowOSTestContext
{
    [Fact]
    public void ForgotPassword_FormState_OffersTheWayBackInTheHeader_AndNotUnderTheForm()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/account/forgot-password");

        var cut = Render<ForgotPasswordPage>();

        var back = Assert.Single(cut.FindAll("a.account-back"));
        Assert.Equal("/account/sign-in", back.GetAttribute("href"));
        Assert.Empty(cut.FindAll(".forgot-footer a[href='/account/sign-in']"));
    }

    [Fact]
    public void ForgotPassword_SentState_IsTheOneCheckMailScreen_WithTheBoardsWayBackTopLeft()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/account/forgot-password?Sent=true");

        var cut = Render<ForgotPasswordPage>();

        // Board CheckMail draws «‹ Назад» top-left (to sign-in); the screen is the shared component, not a banner.
        Assert.Equal("/account/sign-in", Assert.Single(cut.FindAll("a.account-back")).GetAttribute("href"));
        Assert.Single(cut.FindAll(".chm-form"));
        Assert.Empty(cut.FindAll(".forgot-sent"));
    }

    [Fact]
    public void CheckMail_NamesTheAddressInBold_ThreeHintsForAReset_AndAResendThatIsClosedWhileTheServerClockRuns()
    {
        var cut = Render<FlowOS.Web.Components.Shared.CheckMail>(p => p
            .Add(c => c.Lead, "Надіслали на {0}.")
            .Add(c => c.Address, "olena@example.com")
            .Add(c => c.Term, "Воно діє 1 добу.")
            .Add(c => c.ResendAction, "/account/forgot-password/resend")
            .Add(c => c.ChangeHref, "/account/forgot-password")
            .Add(c => c.SecondsLeft, 42)
            .Add(c => c.PhoneHint, true));

        Assert.Equal("olena@example.com", cut.Find(".chm-lead b").TextContent);
        Assert.Contains("Воно діє 1 добу.", cut.Find(".chm-lead").TextContent);
        Assert.Equal(3, cut.FindAll(".chm-hints li").Count);
        Assert.NotNull(cut.Find(".chm-resend-key").GetAttribute("disabled"));
        Assert.Equal("42", cut.Find("#auth-resend").GetAttribute("data-remaining"));
        Assert.Contains("0:42", cut.Find("[data-resend-wait]").TextContent);
    }

    [Fact]
    public void CheckMail_WithNoAddressToShow_SaysTheSentenceWithoutOne_AndTheResendIsOpen()
    {
        var cut = Render<FlowOS.Web.Components.Shared.CheckMail>(p => p
            .Add(c => c.Lead, "Надіслали листа.")
            .Add(c => c.Address, (string?)null)
            .Add(c => c.Term, "Воно діє 1 добу.")
            .Add(c => c.ResendAction, "/account/resend-confirmation")
            .Add(c => c.ChangeHref, "/me/settings?active=security"));

        Assert.Empty(cut.FindAll(".chm-lead b"));
        Assert.StartsWith("Надіслали листа.", cut.Find(".chm-lead").TextContent);
        Assert.Equal(2, cut.FindAll(".chm-hints li").Count);
        Assert.Null(cut.Find(".chm-resend-key").GetAttribute("disabled"));
        Assert.Empty(cut.FindAll("[data-resend-wait]"));
    }

    [Theory]
    [InlineData("/account/tenant-unavailable")]
    [InlineData("/account/tenant-unavailable?state=setup-incomplete")]
    public void TenantUnavailable_DrawsNoIcon_AndKeepsTitleBodyPrimaryAndSignOut(string url)
    {
        Services.AddSingleton<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>(new SignedInOwner());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost{url}");

        var cut = Render<TenantUnavailablePage>();

        Assert.Empty(cut.FindAll(".tu-icon-wrap"));
        Assert.Single(cut.FindAll("h1"));
        Assert.Single(cut.FindAll("a.auth-submit"));
        Assert.Single(cut.FindAll("form.auth-back[action='/account/logout'][method='post'] button[type='submit']"));
    }
}
