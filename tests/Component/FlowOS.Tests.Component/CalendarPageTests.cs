using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1985 — the calendar shows ALL of an actor's events (the aggregate loader: student bookings +
// teacher classes + host studio events), not just the student/participation feed. Otherwise a
// teacher/host's own created events never appear on their calendar.
public sealed class CalendarPageTests : FlowOSTestContext
{
    [Fact]
    public async Task Calendar_RendersEventsFromAggregateLoader_NotStudentOnly()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // The student-only loader is EMPTY; the aggregate (all the actor's feeds) carries the created
        // event. If the page still used GetLoader (student-only), today's cell would have no line.
        Services.AddScoped<IActiveFeedStore>(_ => new AggregateOnlyFeedStore(MakeItem("Teacher class", today)));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        Assert.Single(todayCell.QuerySelectorAll(".fcal-line"));
    }

    // #2564 — space authoring belongs to Settings and the host wizard, not the calendar. Regression
    // guard for the retired cal-nav-link to /practitioner/venues: even a Host-facet render (tenant_id
    // claim present) must offer no hall-authoring control.
    [Fact]
    public async Task Calendar_HostFacet_OffersNoHallAuthoringControl()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new AggregateOnlyFeedStore(MakeItem("Class", DateOnly.FromDateTime(DateTime.UtcNow))));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        Assert.Empty(cut.FindAll("a[href='/practitioner/venues']"));
        Assert.Empty(cut.FindAll(".cal-nav-link"));
    }

    // Student/participation feed empty; the aggregate carries the created event — so a test that sees
    // the event on the calendar proves the page reads the aggregate loader, not GetLoader.
    private sealed class AggregateOnlyFeedStore(IEventFeedItem item) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([item]);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([]);
    }

    private static TestCalItem MakeItem(string title, DateOnly date)
    {
        var start = new DateTimeOffset(date.Year, date.Month, date.Day, 10, 0, 0, TimeSpan.Zero);
        return new(Guid.NewGuid(), title, start, start.AddHours(1), "Studio", "wood", 0, null, null, FeedItemKind.Schedule);
    }

    private sealed record TestCalItem(
        Guid Id, string Title,
        DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? DisciplineElement,
        int CapacityTotal, int? CapacityBooked,
        Guid? BookingId, FeedItemKind Kind) : IEventFeedItem
    {
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => DisciplineElement;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.StudioPhotoUrl => null;
        string? IEventFeedItem.Location => null;
    }
}
