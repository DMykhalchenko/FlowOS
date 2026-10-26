using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

/// <summary>
/// Regression cover for #3929, the last unfixed instance of the family (#3849 reset-password, #3924
/// forgot-password). FlowLanguageSwitcher is itself a &lt;form&gt; (posts to /culture/set), and a form
/// nested in a form is dropped by the HTML PARSER — so nested inside the signup form, its EN|UA keys
/// became submit buttons of the signup form instead.
/// </summary>
/// <remarks>
/// A bUnit DOM is a PARSE-time DOM, which is exactly the window the defect lives in — the browser
/// repairs itself once the circuit connects.
/// </remarks>
public sealed class CompleteFacebookSignupLanguageSwitcherTests : FlowOSTestContext
{
    [Fact]
    public void OffersTheLanguageSwitcher()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/complete-facebook-signup-form");

        var cut = Render<CompleteFacebookSignupPage>();

        Assert.Single(cut.FindAll(".auth-util form.flow-lang-switch"));

        // Separated="true" is the auth-funnel variant: two culture keys, never the cycle button.
        var cultures = cut.FindAll(".auth-util button.flow-lang-opt")
            .Select(b => b.GetAttribute("value") ?? string.Empty)
            .ToArray();
        Assert.Equal(["uk", "en"], cultures);
    }

    // The switcher's own form must survive the parse, which it only does outside the signup form. Under
    // the defect this element existed as two orphaned submit buttons of form.signin-fields instead.
    [Fact]
    public void KeepsTheSwitcherOutsideTheSignupForm()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/complete-facebook-signup-form");

        var cut = Render<CompleteFacebookSignupPage>();

        Assert.Single(cut.FindAll("form.signin-fields"));
        Assert.Empty(cut.FindAll("form.signin-fields form.flow-lang-switch"));
        Assert.Empty(cut.FindAll("form.signin-fields button.flow-lang-opt"));
    }

    // Canon order is fields → EN|UA → dock (SignInPage, VerifyEmailPage). Hoisting the switcher past a
    // dock left inside the form would satisfy every assertion above while putting the switcher LAST in
    // the tab order — painted above the fixed dock, reached after it. So assert the order, not only the
    // ancestry, and that the dock still submits the form it no longer wraps.
    [Fact]
    public void OrdersFieldsThenSwitcherThenDock()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/complete-facebook-signup-form");

        var cut = Render<CompleteFacebookSignupPage>();

        // DEC-158 (#6913) — the confirm key is IN the form now and there is no dock; the order that still matters is
        // form, then the switcher OUTSIDE it (a form nested in a form is dropped by the HTML parser, #3924).
        var order = cut.FindAll("form.signin-fields, .auth-util")
            .Select(e => e.ClassList.Contains("signin-fields") ? "fields" : "switcher")
            .ToArray();
        Assert.Equal(["fields", "switcher"], order);
        Assert.Empty(cut.FindAll(".auth-dock"));

        Assert.Equal("cfsf", cut.Find("form.signin-fields").Id);
        Assert.NotNull(cut.Find("form#cfsf button.auth-submit"));
    }
}
