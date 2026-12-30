// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Shell;

namespace FlowOS.Web.Feed;

// The loaders of «/calendar» for a caller with no circuit (#13874). The roles and the space are read from the claims a sign-in gives the person, as the page reads them.
internal sealed class MyCalendarClient(IActiveFeedStore feed, IPersonPrincipalReader principals, ActiveFacetRoles facets) : IMyCalendarClient
{
    public async Task<MyCalendar> GetAsync(PlatformActorId actor, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (await principals.ReadAsync(actor) is not { } person)
            return new MyCalendar(false, []);

        var roles = await facets.DefaultViewRolesAsync(person);
        var items = await feed.GetAggregateLoader(actor, TenantOf(person), roles)(from, to);
        return new MyCalendar(roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host), Rows(items));
    }

    public async Task<IReadOnlyList<CalendarClass>> GetFollowedAsync(PlatformActorId actor, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        await principals.ReadAsync(actor) is { } person ? Rows(await feed.GetFollowedLoader(actor, TenantOf(person))(from, to)) : [];

    private static TenantId? TenantOf(ClaimsPrincipal person) =>
        Guid.TryParse(person.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value, out var tenant) ? new TenantId(tenant) : null;

    private static IReadOnlyList<CalendarClass> Rows(IReadOnlyList<IEventFeedItem> items) =>
        [.. items.Select(item => CalendarClass.From(item, (item as TrustReflectionFeedItem)?.OccurrenceId))];
}
