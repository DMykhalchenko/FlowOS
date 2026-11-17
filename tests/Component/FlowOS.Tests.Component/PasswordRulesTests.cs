using FlowOS.Web.Components.Pages.Account;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowOS.Tests.Component;

// #7537 / DEC-294 item 3 — the rules of a new password are shown before an error. They are built from the IdentityOptions the reset is judged by, so the list cannot say
// «10» while the server wants 12: the number and the rows come from one source.
public sealed class PasswordRulesTests : FlowOSTestContext
{
    private void UseOptions(Action<PasswordOptions> configure)
    {
        var options = new IdentityOptions();
        configure(options.Password);
        Services.AddSingleton<IOptions<IdentityOptions>>(Options.Create(options));
    }

    private static string[] Tokens(IRenderedComponent<PasswordRules> cut) =>
        [.. cut.FindAll("li[data-pw-rule]").Select(li => li.GetAttribute("data-pw-rule")!)];

    [Fact]
    public void TheDefaultRules_AreTheThreeRowsOfTheBoard()
    {
        UseOptions(p => { p.RequiredLength = 10; p.RequireUppercase = p.RequireLowercase = p.RequireDigit = p.RequireNonAlphanumeric = true; });

        var cut = Render<PasswordRules>(ps => ps.Add(c => c.For, "Password"));

        Assert.Equal(["len:10", "upper lower", "digit symbol"], Tokens(cut));
        Assert.Equal("Password", cut.Find("ul[data-pw-rules]").GetAttribute("data-pw-rules"));
        Assert.All(cut.FindAll("li[data-pw-rule]"), li => Assert.Equal("false", li.GetAttribute("data-met")));
    }

    // The control: a different policy must give a different list, or the three rows above are a constant and not a reading of the options.
    [Fact]
    public void ADifferentPolicy_GivesADifferentList()
    {
        UseOptions(p => { p.RequiredLength = 12; p.RequireUppercase = true; p.RequireLowercase = false; p.RequireDigit = true; p.RequireNonAlphanumeric = false; });

        var cut = Render<PasswordRules>(ps => ps.Add(c => c.For, "Password"));

        Assert.Equal(["len:12", "upper", "digit"], Tokens(cut));
        Assert.Contains("12", cut.FindAll("li")[0].TextContent);
    }

    [Fact]
    public void ARuleThePolicyDoesNotAsk_IsNotListed()
    {
        UseOptions(p => { p.RequiredLength = 8; p.RequireUppercase = p.RequireLowercase = p.RequireDigit = p.RequireNonAlphanumeric = false; });

        var cut = Render<PasswordRules>(ps => ps.Add(c => c.For, "Password"));

        Assert.Equal(["len:8"], Tokens(cut));
    }

    [Fact]
    public void TheResetPage_ShowsTheRulesBesideItsPasswordField_AndTheAddressItIsFor()
    {
        UseOptions(p => p.RequiredLength = 10);
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/account/reset-password?Email=olena%40example.com&Token=tok");

        var cut = Render<ResetPasswordPage>();

        Assert.Single(cut.FindAll("form#rpf ul[data-pw-rules='Password']"));
        Assert.Contains("olena@example.com", cut.Find(".reset-for").TextContent);
    }
}
