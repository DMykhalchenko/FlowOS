using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6673 — the door keeps the promise of the CTA the visitor pressed visible, in one line. Every case shares one
// instrument (`.auth-context`), and the absence cases differ from the positive ones in exactly one thing: an
// unknown value, the code step, or an invite that is more specific than the intent.
public sealed class SignInIntentLineTests : FlowOSTestContext
{
    private IRenderedComponent<TComponent> RenderAt<TComponent>(string url) where TComponent : IComponent
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost{url}");
        return Render<TComponent>();
    }

    // The suite renders in the neutral (English) resources; the Ukrainian lines are the .uk.resx twins.
    [Theory]
    [InlineData("teach", "Let's build your practice")]
    [InlineData("host", "Let's open your space")]
    [InlineData("learn", "Let's find who to learn from")]
    public void AKnownIntent_PutsItsPromiseOnTheDoor(string intent, string line)
    {
        var cut = RenderAt<SignInPage>($"/account/sign-in?mode=register&intent={intent}");

        Assert.Equal(line, cut.Find(".auth-context").TextContent.Trim());
    }

    // Parsed, never echoed (#5201): a value outside the three renders no line at all, and none of its text.
    [Fact]
    public void AnUnknownIntent_RendersNoLine()
    {
        var cut = RenderAt<SignInPage>("/account/sign-in?mode=register&intent=%D0%B2%D1%81%D0%B5-%D0%B1%D0%B5%D0%B7%D0%BA%D0%BE%D1%88%D1%82%D0%BE%D0%B2%D0%BD%D0%BE");

        Assert.Empty(cut.FindAll(".auth-context"));
        Assert.DoesNotContain("все-безкоштовно", cut.Markup);
    }

    [Fact]
    public void TheCodeStep_RendersNoIntentLine()
    {
        var cut = RenderAt<SignInPage>("/account/sign-in?intent=host&phase=code&phone=%2B380501234567");

        Assert.Empty(cut.FindAll(".auth-context"));
    }

    // An invitation names the studio and the person; it is the more specific line, so the intent yields to it.
    [Fact]
    public void AnInvite_ReplacesTheIntentLine()
    {
        var cut = RenderAt<SignInPage>("/account/sign-in?mode=register&intent=teach&invite=tok&invited=Olena&studio=Prana");

        Assert.Empty(cut.FindAll(".auth-context"));
        Assert.NotEmpty(cut.FindAll(".auth-invite"));
    }

    [Theory]
    [InlineData("?intent=teach", "/activate")]
    [InlineData("?intent=host", "/onboarding/host")]
    [InlineData("?intent=learn", "/me/feed")]
    [InlineData("?intent=%2F%2Fevil.example", "/me/feed")]
    [InlineData("", "/me/feed")]
    public void SecureYourAccount_SkipsToWhereTheIntentPoints(string query, string expected)
    {
        var cut = RenderAt<SecureYourAccountPage>($"/account/secure-your-account{query}");

        Assert.Equal(expected, cut.Find("a.auth-submit").GetAttribute("href"));
    }
}
