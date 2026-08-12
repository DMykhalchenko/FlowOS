using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

/// <summary>
/// Regression cover for #3849. The switcher lived INSIDE the form branch, so the three states that do
/// not render the form — invalid/expired link above all — offered no way to change locale at all. A
/// visitor who cannot read the page is exactly the visitor who needs it.
/// </summary>
/// <remarks>
/// Every state is asserted, not only the reported one: the defect was never about the invalid-link
/// copy, it was about WHERE the switcher was mounted, and a test pinned to one state would go green
/// again the moment someone nests it back under a different branch.
/// </remarks>
public sealed class ResetPasswordLanguageSwitcherTests : FlowOSTestContext
{
    [Theory]
    [InlineData("/account/reset-password")]                                             // invalid: no token/email
    [InlineData("/account/reset-password?Email=a%40b.co")]                              // invalid: token missing
    [InlineData("/account/reset-password?Token=tok")]                                   // invalid: email missing
    [InlineData("/account/reset-password?Done=true")]                                   // done
    [InlineData("/account/reset-password?Email=a%40b.co&Token=tok&Error=mismatch")]     // error + form
    [InlineData("/account/reset-password?Email=a%40b.co&Token=tok")]                    // ready
    public void EveryState_OffersTheLanguageSwitcher(string url)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost{url}");

        var cut = Render<ResetPasswordPage>();

        Assert.Single(cut.FindAll(".auth-util form.flow-lang-switch"));

        // Separated="true" is the auth-funnel variant: two culture keys, never the cycle button.
        var cultures = cut.FindAll(".auth-util button.flow-lang-opt")
            .Select(b => b.GetAttribute("value") ?? string.Empty)
            .ToArray();
        Assert.Equal(["en", "uk"], cultures);
    }

    // The control: the states above must genuinely differ, or all six InlineData rows are one test
    // rendering the same markup and the coverage is imaginary.
    [Fact]
    public void InvalidLinkState_RendersNoForm_ButStillSwitches()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/reset-password");

        var cut = Render<ResetPasswordPage>();

        Assert.Empty(cut.FindAll("form.reset-fields"));
        Assert.Single(cut.FindAll(".auth-util form.flow-lang-switch"));
    }

    // Regression cover for #3969. Canon order is fields → EN|UA → dock (ForgotPasswordPage,
    // VerifyEmailPage) — this page rendered dock BEFORE the switcher, the reverse of every sibling.
    // Assert the order, not only presence, and that the hoisted dock still submits the form it no
    // longer wraps.
    [Fact]
    public void ReadyState_OrdersFieldsThenSwitcherThenDock()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/reset-password?Email=a%40b.co&Token=tok");

        var cut = Render<ResetPasswordPage>();

        // Label by the selector that matched, not by ClassList.First() — AuthDock renders a FlowPlate
        // whose first class is the plate's own ("fp"), which says nothing about the dock.
        var order = cut.FindAll("form.reset-fields, .auth-util, .auth-dock")
            .Select(e => e.ClassList.Contains("reset-fields") ? "fields"
                       : e.ClassList.Contains("auth-util") ? "switcher"
                       : "dock")
            .ToArray();
        Assert.Equal(["fields", "switcher", "dock"], order);

        Assert.Equal("rpf", cut.Find("form.reset-fields").Id);
        Assert.Equal("rpf", cut.Find("button.adk-confirm").GetAttribute("form"));
    }
}
