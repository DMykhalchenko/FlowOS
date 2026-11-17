using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Board LinkExpired (#7530): a link that no longer works is one screen — what it was, why, one action — and the
// reason is claimed only where the source can tell it. Each screen test is paired with its control: the same page
// with a live link must NOT show it.
public sealed class ExpiredLinkScreenTests : FlowOSTestContext
{
    [Fact]
    public void AResetLinkWithNoToken_IsTheExpiredScreen_WithOneActionAndTheCombinedReason()
    {
        var cut = Render<ResetPasswordPage>();

        Assert.NotEmpty(cut.FindAll(".expl-form"));
        Assert.Contains("expired or already used", cut.Find(".expl-why").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll("a[href='/account/forgot-password']"));
    }

    [Fact]
    public void AResetLinkWithItsToken_IsTheFormNotTheExpiredScreen()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/reset-password?email=a%40b.c&token=t");

        var cut = Render<ResetPasswordPage>();

        Assert.Empty(cut.FindAll(".expl-form"));
        Assert.NotEmpty(cut.FindAll("form#rpf"));
    }

    [Theory]
    [InlineData("expired", "it has expired")]
    [InlineData("used", "it was already used")]
    public void AResetLinkTheEndpointDiagnosed_NamesItsOwnReason(string error, string reason)
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/reset-password?error={error}");

        var cut = Render<ResetPasswordPage>();

        Assert.Equal(reason, cut.Find(".expl-why").TextContent.Trim());
    }
}
