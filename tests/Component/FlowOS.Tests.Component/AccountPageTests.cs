using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-N12 (#8861): there is no account page — the person is the right part of the «Меню» panel (a sheet on a phone). The route stays for old links
// and redirects; the page body went with Release.Shell.MenuBoard (#10828 layer 7b).
public sealed class AccountPageTests : FlowOSTestContext
{
    [Theory]
    [InlineData("Active", "olena", "/p/olena")]
    [InlineData("Active", "", null)]
    [InlineData("Draft", "olena", null)]
    [InlineData("Suspended", "olena", null)]
    [InlineData("Deleted", "olena", null)]
    public void PublicProfileHrefOf_IsTheSlug_OnlyForAnActiveProfile(string status, string slug, string? expected)
    {
        var profile = new FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "Олена", slug, status, [], [], null, null, DateTimeOffset.UtcNow);

        Assert.Equal(expected, AccountSurface.PublicProfileHrefOf(profile));
    }

    [Fact]
    public void PublicProfileHrefOf_IsNull_ForAPersonWithNoPractitionerProfile() =>
        Assert.Null(AccountSurface.PublicProfileHrefOf(null));

    [Fact]
    public void TheOldLink_LandsOnThePersonsPart_OfThePanelOrTheSheet()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/account");

        Render<AccountPage>();

        Assert.Equal("/me/feed?menu=me", "/" + nav.ToBaseRelativePath(nav.Uri));
    }
}
