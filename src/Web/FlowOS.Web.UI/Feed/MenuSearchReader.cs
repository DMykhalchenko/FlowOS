// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// The search of the menu over the feed's own cells, for the web and for the app (#13900). The identity is the one FeedPage resolves: the actor claim, the tenant claim and the roles of the person's default
// view (ActiveFacetRoles.DefaultViewRolesAsync, D52-N1).
public sealed class MenuSearchReader(CrossFeedSearch search, ActiveFacetRoles facets, IStringLocalizer<PublicResource> localizer) : IMenuSearch
{
    // What one cell of an answer carries at most when its rows open by themselves; the count still says how many there are.
    public const int RowsPerCell = 50;

    public async Task<IReadOnlyList<MenuSearchCell>> GetCellsAsync(ClaimsPrincipal user, CancellationToken cancellationToken) =>
        await WhoAsync(user) is { } who
            ? [.. (await search.GetCellsAsync(who.Actor, who.Tenant, who.Roles)).Select(c => new MenuSearchCell(c.Id, localizer[c.LabelKey]))]
            : [];

    public async Task<IReadOnlyList<MenuSearchHit>> SearchAsync(ClaimsPrincipal user, string query, CancellationToken cancellationToken) =>
        await WhoAsync(user) is { } who
            ? [.. (await search.SearchAsync(who.Actor, who.Tenant, who.Roles, query, cancellationToken)).Select(hit => HitOf(hit, row => new(row.Title, row.FeedTime, row.HasTime)))]
            : [];

    /// <summary>The same answer with every row of a cell and the page of each (#14125): the app has no filtered cell to show the rest in.</summary>
    public async Task<IReadOnlyList<MenuSearchHit>> SearchRowsAsync(ClaimsPrincipal user, string query, CancellationToken cancellationToken)
    {
        if (await WhoAsync(user) is not { } who)
            return [];

        var teachesOrHosts = who.Roles.Contains(FlowOSRoles.Teacher) || who.Roles.Contains(FlowOSRoles.Host);
        return [.. (await search.SearchAsync(who.Actor, who.Tenant, who.Roles, query, cancellationToken, RowsPerCell)).Select(hit => HitOf(hit, row => new(NameOf(row), row.FeedTime, row.HasTime, FoundRowHref.Of(hit, row, teachesOrHosts))))];
    }

    // §6a-subview (#6267) — a hit from a sub-view opens that sub-view (&view=) and names it beside its cell.
    private MenuSearchHit HitOf(CrossFeedHit hit, Func<IEventFeedItem, MenuSearchRow> rowOf) => new(
        hit.GroupId,
        hit.ViewLabelKey is null ? localizer[hit.LabelKey] : $"{localizer[hit.LabelKey]} · {localizer[hit.ViewLabelKey]}",
        hit.Count,
        [.. hit.Top.Select(rowOf)],
        hit.ViewId);

    // The title of a person's row is their nearest class; a row that opens the person says who they are.
    private static string NameOf(IEventFeedItem row) => row.PersonSlug is not null && row.InstructorName is { Length: > 0 } name ? name : row.Title;

    private async Task<(PlatformActorId Actor, TenantId? Tenant, IReadOnlyList<string> Roles)?> WhoAsync(ClaimsPrincipal user)
    {
        if (!Guid.TryParse(user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value, out var actor))
            return null;

        TenantId? tenant = Guid.TryParse(user.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value, out var t) ? new TenantId(t) : null;
        return (new PlatformActorId(actor), tenant, await facets.DefaultViewRolesAsync(user));
    }
}
