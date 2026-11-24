// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #7527 (D32-A9, boards WelcomeSignedOut / DeskSignInSignedOut) — sign-out has no page of its own: the logout redirect lands on the door with
// ?signedOut=1 and the door says «Ви вийшли» once, in a status plate above everything else.
public sealed class SignInSignedOutPlateTests : FlowOSTestContext
{
    private IRenderedComponent<SignInPage> RenderAt(string query)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost/account/sign-in{query}");

        return Render<SignInPage>();
    }

    [Fact]
    public void AfterSignOut_TheDoorSaysSoInAStatusPlate_FirstInTheView()
    {
        var cut = RenderAt("?signedOut=1");

        var plate = cut.Find("[data-testid='auth-signedout']");
        Assert.Equal("status", plate.GetAttribute("role"));
        Assert.Equal("You have signed out", plate.TextContent.Trim());
        Assert.Equal("auth-signedout", plate.ParentElement!.Children[0].GetAttribute("data-testid"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?signedOut=0")]
    [InlineData("?signedOut=true")]
    public void WithoutTheSignOutQuery_NoPlateIsDrawn(string query)
    {
        var cut = RenderAt(query);

        Assert.Empty(cut.FindAll("[data-testid='auth-signedout']"));
    }
}
