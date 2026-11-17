using Bunit;
using FlowOS.Web.Account;
using FlowOS.Web.Components.Pages.Account;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #8450 — boards VerifyEmail / DeskVerifyEmail: «Пошту підтверджено», the sentence naming the address,
// the primary «Продовжити». The address is shown only when the confirm endpoint sealed it; a raw query
// value must never reach a sentence that says «this is now bound to your account».
public sealed class VerifyEmailPageTests : FlowOSTestContext
{
    private const string Address = "olena@example.com";

    [Fact]
    public void Confirmed_NamesTheSealedAddress_AndOffersContinue()
    {
        var sealedAddress = VerifiedEmailAddress.Seal(Services.GetRequiredService<IDataProtectionProvider>(), Address);

        var cut = RenderAt($"/account/verify-email?success=true&address={Uri.EscapeDataString(sealedAddress)}");

        Assert.Equal("Email confirmed", cut.Find("h1").TextContent);
        Assert.Equal($"{Address} is now linked to your account.", cut.Find("p.verify-lead").TextContent);
        Assert.Equal("Continue", cut.Find("a.auth-submit").TextContent.Trim());
    }

    [Fact]
    public void Confirmed_WithARawAddressInTheQuery_DoesNotShowIt()
    {
        var cut = RenderAt($"/account/verify-email?success=true&address={Uri.EscapeDataString("someone@else.example")}");

        Assert.DoesNotContain("someone@else.example", cut.Markup);
        Assert.Equal("Your address is confirmed — it is now linked to your account.", cut.Find("p.verify-lead").TextContent);
    }

    [Fact]
    public void Confirmed_WithNoAddress_StillStatesTheBinding()
    {
        var cut = RenderAt("/account/verify-email?success=true");

        Assert.Equal("Email confirmed", cut.Find("h1").TextContent);
        Assert.Single(cut.FindAll("p.verify-lead"));
    }

    [Fact]
    public void Failed_IsTheExpiredLinkScreenWithOneAction()
    {
        AnonymousVisitor();

        var cut = RenderAt("/account/verify-email?failed=true");

        // Board LinkExpired (#7530): the failed link is the shared expired screen — the combined reason an e-mail token can
        // tell, and ONE action (the resend, or the sign-in that leads to it).
        Assert.Empty(cut.FindAll(".verify-error"));
        Assert.Contains("expired or already used", cut.Find(".expl-why").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Email confirmed", cut.Markup);
        Assert.Single(cut.FindAll(".auth-submit"));
    }

    [Theory]
    [InlineData("expired", "it has expired")]
    [InlineData("used", "it was already used")]
    public void Failed_WithADiagnosedReason_NamesIt(string reason, string text)
    {
        AnonymousVisitor();

        var cut = RenderAt($"/account/verify-email?failed=true&reason={reason}");

        Assert.Equal(text, cut.Find(".expl-why").TextContent.Trim());
    }

    [Fact]
    public void Waiting_IsTheOneCheckMailScreen_NotTheConfirmedSentence()
    {
        var cut = RenderAt("/account/verify-email");

        Assert.Single(cut.FindAll(".chm-form"));
        Assert.Equal("/account/resend-confirmation", cut.Find("#auth-resend").GetAttribute("action"));
        Assert.Equal("check-mail", cut.Find("#auth-resend input[name=back]").GetAttribute("value"));
        Assert.DoesNotContain("linked to your account", cut.Markup);
    }

    [Fact]
    public void SealedAddress_OpensOnlyWhatWasSealed()
    {
        var protection = Services.GetRequiredService<IDataProtectionProvider>();
        var sealedAddress = VerifiedEmailAddress.Seal(protection, Address);

        Assert.Equal(Address, VerifiedEmailAddress.Open(protection, sealedAddress));
        Assert.Null(VerifiedEmailAddress.Open(protection, sealedAddress + "x"));
        Assert.Null(VerifiedEmailAddress.Open(protection, Address));
        Assert.Null(VerifiedEmailAddress.Open(protection, null));
    }

    // The resend link of the failed state asks whether the visitor is signed in; the app cascades that from the router.
    private void AnonymousVisitor()
    {
        var provider = Substitute.For<AuthenticationStateProvider>();
        provider.GetAuthenticationStateAsync().Returns(Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()))));
        Services.AddSingleton(provider);
        RenderTree.Add<CascadingAuthenticationState>();
    }

    private IRenderedComponent<VerifyEmailPage> RenderAt(string url)
    {
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"http://localhost{url}");
        return Render<VerifyEmailPage>();
    }
}
