using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2552 (epic #2473) — /practitioner/collaborations/new is no longer a screen. #2543 gave
// InviteCollaborationCommand its real home: the studio's «Практики» feed cell, invited inline via
// the dock. The route survives only as a redirect so an old link/bookmark lands on the cell.
//
// The tests this file replaces asserted the retired form's chrome (the handle field, submit
// behaviour, forbidden state) — true of a surface that no longer exists.
public sealed class InviteCollaborationPageTests : FlowOSTestContext
{
    [Fact]
    public void InviteCollaborationPage_RedirectsToTheLeadersPage()
    {
        Render<InviteCollaborationPage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith(FlowOS.Web.Settings.SettingsDeepLinks.LeadersRoute, nav.Uri);   // «Ведучі → + Запросити викладача» (#9352), the same InviteCollaborationCommand
    }
}
