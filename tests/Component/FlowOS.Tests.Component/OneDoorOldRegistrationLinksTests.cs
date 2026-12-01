using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// D32-A1 (DEC-290, #7526) — one door for signing in and for a new account. There is no registration mode and no registration endpoint; a link written before that (a bookmark, an e-mail already sent)
// still lands on the door: `/account/register` is a redirect, and `?mode=register` is read only to be dropped.
public sealed class OneDoorOldRegistrationLinksTests : FlowOSTestContext
{
    private string PathAndQuery => new Uri(Services.GetRequiredService<NavigationManager>().Uri).PathAndQuery;

    private void At(string url)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost{url}");
    }

    [Fact]
    public void TheOldRegisterAddress_LandsOnTheDoor_WithItsQuery_AndNoMode()
    {
        At("/account/register?intent=teach&invite=tok");

        Render<RegisterPage>();

        Assert.Equal("/account/sign-in?invite=tok&intent=teach", PathAndQuery);
    }

    [Fact]
    public void TheOldRegisterAddress_WithNoQuery_LandsOnTheBareDoor()
    {
        At("/account/register");

        Render<RegisterPage>();

        Assert.Equal("/account/sign-in", PathAndQuery);
    }

    [Fact]
    public void ADoorLinkWithTheRetiredMode_LosesItAndKeepsTheRest()
    {
        At("/account/sign-in?mode=register&intent=teach");

        Render<SignInPage>();

        Assert.Equal("/account/sign-in?intent=teach", PathAndQuery);
    }

    // The control beside it: a door link without the retired mode is left exactly where it is.
    [Fact]
    public void ADoorLinkWithoutTheMode_IsNotRedirected()
    {
        At("/account/sign-in?intent=teach");

        Render<SignInPage>();

        Assert.Equal("/account/sign-in?intent=teach", PathAndQuery);
    }
}
