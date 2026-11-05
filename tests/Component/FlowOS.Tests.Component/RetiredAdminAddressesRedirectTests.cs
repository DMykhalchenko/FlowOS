using FlowOS.Web.Components.Pages.Admin.Analytics;
using FlowOS.Web.Components.Pages.Admin.Bookings;
using FlowOS.Web.Components.Pages.Admin.LearningPaths;
using FlowOS.Web.Components.Pages.Admin.Notifications;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #9575 — five retired /admin addresses answered /error/404 on the #9390 walk. Each now redirects to the nearest live
// place; the component is also checked to be ROUTED at the address, because rendering it directly would pass for an
// address nobody routes to (the same trap as #8355).
public sealed class RetiredAdminAddressesRedirectTests : FlowOSTestContext
{
    [Fact]
    public void AdminBookings_GoesToTheFeed() =>
        AssertRedirect<BookingListPage>("/admin/bookings", "/me/feed");

    [Fact]
    public void AdminBookingsWaitlist_GoesToTheFeed() =>
        AssertRedirect<WaitlistPage>("/admin/bookings/waitlist", "/me/feed");

    [Fact]
    public void AdminAnalytics_GoesToTheStudioOverview() =>
        AssertRedirect<AnalyticsPage>("/admin/analytics", "/me/feed?group=studio");

    [Fact]
    public void AdminLearningPaths_GoesToTheSpaceLearningPathsCategory() =>
        AssertRedirect<LearningPathsPage>("/admin/learning-paths", "/settings?active=space-learning-paths");

    [Fact]
    public void AdminNotifications_GoesToTheSpaceNotificationsCategory() =>
        AssertRedirect<NotificationsPage>("/admin/notifications", "/settings?active=space-notification-defaults");

    private void AssertRedirect<TPage>(string route, string expectedPathAndQuery)
        where TPage : IComponent
    {
        var routes = typeof(TPage)
            .GetCustomAttributes(typeof(RouteAttribute), inherit: false)
            .Cast<RouteAttribute>()
            .Select(a => a.Template);
        Assert.Contains(route, routes);

        Render<TPage>();

        var uri = new Uri(Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Equal(expectedPathAndQuery, uri.PathAndQuery);
    }
}
