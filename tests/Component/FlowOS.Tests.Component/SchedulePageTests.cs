using Bunit;
using FlowOS.Web.Components.Pages.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-C12 (#9909) — «Мій розклад» is the calendar: the route redirects to /calendar, where week and month show the classes the person leads or owns in any
// space and a row opens the detail. It used to render the studios of the person's ACTIVE collaborations (booking-open only, rows read-only), so a class led in
// another space was empty in its week and dead in its month.
public sealed class SchedulePageTests : FlowOSTestContext
{
    [Fact]
    public void TheRoute_RedirectsToTheCalendar_AndRendersNoScheduleOfItsOwn()
    {
        var nav = Services.GetRequiredService<NavigationManager>();

        var cut = Render<SchedulePage>();

        Assert.EndsWith("/calendar", nav.Uri, StringComparison.Ordinal);
        Assert.Empty(cut.Markup.Trim());
    }
}
