using FlowOS.Web.Components.Pages.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2321 — /practitioner/calendar was never actually reachable from the dock (FlowDock.razor's Календар
// key is hardcoded to /calendar for every facet, no per-facet branching) and duplicated data /calendar's
// aggregate loader already includes. This route survives only as a deep-link fallback.
public sealed class HostCalendarPageTests : FlowOSTestContext
{
    [Fact]
    public void HostCalendarPage_RedirectsToCalendar()
    {
        var cut = Render<HostCalendarPage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/calendar", nav.Uri);
    }
}
