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
    public void ForgotPassword_SentState_HasNoHeaderBack_ItsOwnLinkBackToSignInRemains()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/account/forgot-password?Sent=true");

        var cut = Render<ForgotPasswordPage>();

        Assert.Empty(cut.FindAll("a.account-back"));
        Assert.Single(cut.FindAll(".forgot-footer a[href='/account/sign-in']"));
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
        Assert.Single(cut.FindAll(".auth-back a[href='/account/sign-out']"));
    }
}
