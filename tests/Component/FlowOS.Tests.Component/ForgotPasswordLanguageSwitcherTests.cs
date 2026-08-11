using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

/// <summary>
/// Regression cover for #3924, the twin of #3849 one page up the reset funnel. The switcher lived
/// INSIDE the form branch, so the Sent state offered no way to change locale at all — and, because
/// FlowLanguageSwitcher is itself a &lt;form&gt;, the nesting was dropped by the HTML parser and its
/// EN|UA keys became submit buttons of the EMAIL form.
/// </summary>
/// <remarks>
/// Both states are asserted, not only the reported one: the defect was never about the Sent copy, it
/// was about WHERE the switcher is mounted, and a test pinned to one state would go green again the
/// moment someone nests it back under a different branch. A bUnit DOM is a PARSE-time DOM, which is
/// exactly the window the defect lives in — the browser repairs itself once the circuit connects.
/// </remarks>
public sealed class ForgotPasswordLanguageSwitcherTests : FlowOSTestContext
{
    [Theory]
    [InlineData("/account/forgot-password")]            // form state
    [InlineData("/account/forgot-password?Sent=true")]  // sent state — rendered no switcher at all
    public void EveryState_OffersTheLanguageSwitcher(string url)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost{url}");

        var cut = Render<ForgotPasswordPage>();

        Assert.Single(cut.FindAll(".auth-util form.flow-lang-switch"));

        // Separated="true" is the auth-funnel variant: two culture keys, never the cycle button.
        var cultures = cut.FindAll(".auth-util button.flow-lang-opt")
            .Select(b => b.GetAttribute("value") ?? string.Empty)
            .ToArray();
        Assert.Equal(["en", "uk"], cultures);
    }

    // The switcher's own form must survive the parse, which it only does outside the email form. Under
    // the defect this element existed as two orphaned submit buttons of form.forgot-fields instead.
    [Fact]
    public void FormState_KeepsTheSwitcherOutsideTheEmailForm()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/forgot-password");

        var cut = Render<ForgotPasswordPage>();

        Assert.Single(cut.FindAll("form.forgot-fields"));
        Assert.Empty(cut.FindAll("form.forgot-fields form.flow-lang-switch"));
        Assert.Empty(cut.FindAll("form.forgot-fields button.flow-lang-opt"));
    }

    // Canon order is fields → EN|UA → dock (SignInPage, VerifyEmailPage). Hoisting the switcher past a
    // dock left inside the form would satisfy every assertion above while putting the switcher LAST in
    // the tab order — painted above the fixed dock, reached after it. So assert the order, not only the
    // ancestry, and that the dock still submits the form it no longer wraps.
    [Fact]
    public void FormState_OrdersFieldsThenSwitcherThenDock()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/forgot-password");

        var cut = Render<ForgotPasswordPage>();

        // Label by the selector that matched, not by ClassList.First() — AuthDock renders a FlowPlate
        // whose first class is the plate's own ("fp"), which says nothing about the dock.
        var order = cut.FindAll("form.forgot-fields, .auth-util, .auth-dock")
            .Select(e => e.ClassList.Contains("forgot-fields") ? "fields"
                       : e.ClassList.Contains("auth-util") ? "switcher"
                       : "dock")
            .ToArray();
        Assert.Equal(["fields", "switcher", "dock"], order);

        Assert.Equal("fpf", cut.Find("form.forgot-fields").Id);
        Assert.Equal("fpf", cut.Find("button.adk-confirm").GetAttribute("form"));
    }

    // The control: the two states above must genuinely differ, or the Theory is one test rendered twice
    // and the coverage is imaginary.
    [Fact]
    public void SentState_RendersNoForm_ButStillSwitches()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/forgot-password?Sent=true");

        var cut = Render<ForgotPasswordPage>();

        Assert.Empty(cut.FindAll("form.forgot-fields"));
        Assert.Single(cut.FindAll(".auth-util form.flow-lang-switch"));
    }
}
