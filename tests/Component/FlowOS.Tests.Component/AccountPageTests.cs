using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7655 (D46-N2, DEC-349) — «Акаунт», where the header avatar leads. It holds what the avatar's popover held, so each
// of those rows is pinned here by its destination, not by the text it happens to carry.
public sealed class AccountPageTests : FlowOSTestContext
{
    private IRenderedComponent<AccountPage> RenderPage(AccountSurface? surface = null)
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        surface ??= new AccountSurface("Олена Коваль", "О", null, null, []);
        return Render<AccountPage>(p => p.AddCascadingValue(surface));
    }

    [Fact]
    public void ShowsTheNameAndTheAvatarOfThePerson()
    {
        var cut = RenderPage();

        Assert.Contains("Олена Коваль", cut.Find(".acc-name").TextContent);
        Assert.Equal("О", cut.Find(".acc-head svg").GetAttribute("aria-label"));
    }

    [Fact]
    public void PublicProfileIsTheFirstRow()
    {
        var cut = RenderPage();

        var first = cut.FindAll("a.acc-row").First();
        Assert.Equal("/me/profile", first.GetAttribute("href"));
        Assert.Contains("→", first.TextContent);
    }

    [Fact]
    public void ThemeAndLanguageAreLiveControlsOnTheScreen()
    {
        var cut = RenderPage();

        Assert.NotNull(cut.Find("button.flow-theme-switch"));
        Assert.NotNull(cut.Find("form.flow-lang-switch"));
    }

    // The rows the popover carried are all reachable from here (DoD 1 of #7655).
    [Fact]
    public void EveryItemOfTheOldMenuIsReachable()
    {
        var cut = RenderPage(new AccountSurface("A", "A", null, "/admin/settings/billing/plans",
            [new PlatformLink("/platform", "Platform", "dashboard")]));

        var hrefs = cut.FindAll("a.acc-row").Select(a => a.GetAttribute("href")).ToList();
        Assert.Contains("/settings", hrefs);
        Assert.Contains("/admin/settings/billing/plans", hrefs);
        Assert.Contains("/platform", hrefs);
        Assert.Contains("/account/settings/security", hrefs);
        Assert.Contains("/settings?active=notifications", hrefs);
        Assert.Contains("/me/whats-new", hrefs);

        var logout = cut.Find("form.acc-signout");
        Assert.Equal("post", logout.GetAttribute("method"));
        Assert.Equal("/account/logout", logout.GetAttribute("action"));
        Assert.NotNull(logout.QuerySelector("button[type='submit']"));
    }

    // A row that does not apply is absent, not disabled (spec: Required states).
    [Fact]
    public void GatedRowsAreAbsent_WhenTheShellResolvedNothingForThem()
    {
        var cut = RenderPage();

        var hrefs = cut.FindAll("a.acc-row").Select(a => a.GetAttribute("href")).ToList();
        Assert.DoesNotContain("/admin/settings/billing/plans", hrefs);
        Assert.DoesNotContain(hrefs, h => h!.StartsWith("/platform"));
    }

    [Fact]
    public void WithoutTheShellsSurface_StillRendersAndSignsOut()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");

        var cut = Render<AccountPage>();

        Assert.NotNull(cut.Find("form[action='/account/logout']"));
    }

    [Fact]
    public void ThePageIsOneH1_AndTheSectionsAreH2()
    {
        var cut = RenderPage();

        Assert.Single(cut.FindAll("h1"));
        Assert.True(cut.FindAll("h2").Count >= 2);
    }
}
