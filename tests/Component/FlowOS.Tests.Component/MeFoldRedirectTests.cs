using Bunit;
using FlowOS.Web.Components.Pages.Admin;
using FlowOS.Web.Components.Pages.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #2903 — the .me-tabs standalone lists folded away: /me/bookings and /me/history are already the
// future half and scroll-back of «Актуальне», and a membership is a fact on the profile. The three
// routes survive ONLY as redirects, deliberately, so inbound deep-links (notifications' booking/
// waitlist targets) keep resolving. These lock the redirect TARGETS — the one behaviour the fold must
// never regress, and the one a live screenshot cannot assert (a redirect leaves nothing to look at).
public sealed class MeFoldRedirectTests : FlowOSTestContext
{
    [Fact]
    public void Bookings_RedirectsToFeed()
    {
        Render<MyBookingsPage>();
        Assert.EndsWith("/me/feed", Nav().Uri);
    }

    [Fact]
    public void History_RedirectsToFeed()
    {
        Render<MyHistoryPage>();
        Assert.EndsWith("/me/feed", Nav().Uri);
    }

    [Fact]
    public void Membership_RedirectsToAccount()
    {
        Render<MyMembershipPage>();
        Assert.EndsWith("/me/account", Nav().Uri);
    }

    // 22j / 22q (#8337) — the student's identity page is gone; its route survives only as a redirect.
    [Fact]
    public void Profile_RedirectsToAccount()
    {
        Render<MyProfileRedirectPage>();
        Assert.EndsWith("/me/account", Nav().Uri);
    }

    // #3652 — bare /admin had no screen of its own and fell through to /error/404, even though it is
    // the obvious address a host types to manage their studio. Redirects to the host facet's home
    // (FacetRoutes.Home) rather than a hand-picked route, same reasoning as the redirects above.
    [Fact]
    public void Admin_RedirectsToHostHome()
    {
        Render<AdminIndexPage>();
        Assert.EndsWith("/me/feed", Nav().Uri);
    }

    private NavigationManager Nav() => Services.GetRequiredService<NavigationManager>();
}
