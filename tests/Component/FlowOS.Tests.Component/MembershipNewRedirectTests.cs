// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages.Admin.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #10946 — /admin/memberships/new is a redirect to the sheet «Новий абонемент»: every old link — a bookmark, an e-mail, a student's card before the change — still arrives, with the student chosen when it named one.
public sealed class MembershipNewRedirectTests : FlowOSTestContext
{
    private string PathAndQuery => new Uri(Services.GetRequiredService<NavigationManager>().Uri).PathAndQuery;

    [Fact]
    public void TheOldAddress_LandsOnTheCellWithTheSheetOpen()
    {
        Render<MembershipNewRedirectPage>();

        Assert.Equal("/me/feed?group=memberships&issue=true", PathAndQuery);
    }

    [Fact]
    public void TheOldAddressWithAStudent_CarriesThatStudentToTheSheet()
    {
        var student = Guid.NewGuid();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/memberships/new?clientId={student}");

        Render<MembershipNewRedirectPage>();

        Assert.Equal($"/me/feed?group=memberships&issue=true&for={student}", PathAndQuery);
    }
}
