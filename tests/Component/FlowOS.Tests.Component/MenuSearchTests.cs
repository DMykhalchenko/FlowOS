// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #13900 — the search of «Меню» over IMenuSearch.
public sealed class MenuSearchTests : FlowOSTestContext
{
    // In the app CurrentCulture is the device's and CurrentUICulture the interface's: the day of a found row is written in the interface's words.
    [Fact]
    public void TheDayOfAFoundRow_IsInTheLanguageOfTheInterface()
    {
        var (culture, ui) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            CultureInfo.CurrentUICulture = new CultureInfo("uk-UA");
            Services.AddCascadingValue(_ => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity("test")))));
            Services.AddScoped<IMenuSearch>(_ => new OneHit());
            var cut = Render<MenuSearch>();

            cut.Find("input").Input("Хатха");
            cut.Find("button.ms-run").Click();

            cut.WaitForAssertion(() => Assert.Equal("30 груд.", cut.Find(".ms-hit .ms-s").TextContent.Trim()));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, ui);
        }
    }

    // The app opens the page in the browser, so the address does not change and nothing else would close the menu.
    [Fact]
    public void AnOpenedResult_TellsTheMenu()
    {
        Services.AddCascadingValue(_ => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity("test")))));
        Services.AddScoped<IMenuSearch>(_ => new OneHit());
        var opened = 0;
        var cut = Render<MenuSearch>(p => p.Add(c => c.OnOpened, () => opened++));
        cut.Find("input").Input("Хатха");
        cut.Find("button.ms-run").Click();

        cut.WaitForElement(".ms-hit").Click();

        Assert.Equal(1, opened);
        Assert.EndsWith("/me/feed?group=actual&q=%D0%A5%D0%B0%D1%82%D1%85%D0%B0", Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
    }

    private sealed class OneHit : IMenuSearch
    {
        public Task<IReadOnlyList<MenuSearchCell>> GetCellsAsync(ClaimsPrincipal user, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MenuSearchCell>>([]);

        public Task<IReadOnlyList<MenuSearchHit>> SearchAsync(ClaimsPrincipal user, string query, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MenuSearchHit>>([new("actual", "Актуальне", 1, [new("Хатха-йога", new DateTimeOffset(2026, 12, 30, 11, 0, 0, TimeSpan.Zero), true)], null)]);
    }
}
