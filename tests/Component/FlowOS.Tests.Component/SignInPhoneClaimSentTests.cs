// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-365 (#7378) — the door after the claim letter went out: `?claim=sent&to=<masked email>`. One sentence above the ordinary phone step, and only when the
// address has the exact shape the door writes.
public sealed class SignInPhoneClaimSentTests : FlowOSTestContext
{
    private IRenderedComponent<SignInPage> RenderAt(string query)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost/account/sign-in{query}");
        return Render<SignInPage>();
    }

    [Fact]
    public void TheLetterWasSent_SaysSo_WithTheMaskedAddress_AndKeepsThePhoneStep()
    {
        var cut = RenderAt($"?claim=sent&to={Uri.EscapeDataString("m•••@gmail.com")}");

        var line = cut.Find(".auth-hint[role=status]");
        Assert.Contains("We sent a letter to m•••@gmail.com", line.TextContent, StringComparison.Ordinal);
        Assert.Contains("valid for 24 hours", line.TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll("input[name=PhoneNumber]"));
        Assert.Empty(cut.FindAll(".auth-error"));
    }

    [Theory]
    [InlineData("?claim=sent&to=support%40evil.example")]
    [InlineData("?claim=sent&to=m%E2%80%A2%E2%80%A2%E2%80%A2%40evil.example%2Fpay")]
    [InlineData("?claim=sent")]
    [InlineData("?claim=other&to=m%E2%80%A2%E2%80%A2%E2%80%A2%40gmail.com")]
    [InlineData("?to=m%E2%80%A2%E2%80%A2%E2%80%A2%40gmail.com")]
    public void AnythingThatIsNotTheDoorsOwnShape_SaysNothing(string query)
    {
        var cut = RenderAt(query);

        Assert.DoesNotContain("We sent a letter", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".auth-hint[role=status]"));
        Assert.DoesNotContain("evil.example", cut.Find(".auth-view").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOrdinaryVisit_HasNoSuchLine()
    {
        Assert.DoesNotContain("We sent a letter", RenderAt("").Markup, StringComparison.Ordinal);
    }
}
