// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.WebUtilities;

namespace FlowOS.Web.Components.Shared;

public enum MenuPlaceKind
{
    Learning,
    Teaching,
    Space,
    Create,
}

// «Меню» variant D (D52-N13, boards MenuPlaces*): the row of places over the menu. It is a function of what the person HOLDS — never of an active role (DEC-395) — and it
// switches only which place's content the menu shows: the rail keys and every right stay as they are.
public static class MenuPlaces
{
    public static IReadOnlyList<MenuPlaceKind> Row(bool hasSpace, bool teaches)
    {
        List<MenuPlaceKind> row = [MenuPlaceKind.Learning];
        if (teaches)
            row.Add(MenuPlaceKind.Teaching);
        if (hasSpace)
            row.Add(MenuPlaceKind.Space);
        row.Add(MenuPlaceKind.Create);
        return row;
    }

    // The place shown when the menu opens: the place of the page under it; on a page that belongs to none (the calendar, «Актуальне») the one picked last (D52-N21),
    // and with no pick the person's own first place. A person with no roles has only «Навчання» (and «+», which is never a default).
    public static MenuPlaceKind Default(string currentRelativeUri, bool hasSpace, bool teaches, MenuPlaceKind? picked = null)
    {
        var row = Row(hasSpace, teaches);
        if (PlaceOfPage(currentRelativeUri) is { } page && row.Contains(page))
            return page;
        if (picked is { } last && row.Contains(last))
            return last;

        return hasSpace ? MenuPlaceKind.Space : teaches ? MenuPlaceKind.Teaching : MenuPlaceKind.Learning;
    }

    private static MenuPlaceKind? PlaceOfPage(string relativeUri)
    {
        var hash = relativeUri.IndexOf('#');
        if (hash >= 0)
            relativeUri = relativeUri[..hash];
        var q = relativeUri.IndexOf('?');
        var path = (q >= 0 ? relativeUri[..q] : relativeUri).Trim('/');
        var group = q >= 0 && QueryHelpers.ParseQuery(relativeUri[q..]).TryGetValue("group", out var g) ? g.ToString() : string.Empty;

        if (path.StartsWith("admin", StringComparison.OrdinalIgnoreCase) || SpaceGroups.Contains(group))
            return MenuPlaceKind.Space;
        if (path.StartsWith("practitioner/", StringComparison.OrdinalIgnoreCase) || TeachingGroups.Contains(group))
            return MenuPlaceKind.Teaching;
        if (path.Equals("practitioners", StringComparison.OrdinalIgnoreCase) || LearningGroups.Contains(group))
            return MenuPlaceKind.Learning;

        return null;
    }

    private static readonly HashSet<string> SpaceGroups =
    [
        FeedGroupPolicy.StudioId, FeedGroupPolicy.ClientsId, FeedGroupPolicy.MembershipsId, FeedGroupPolicy.MembershipPlansId, FeedGroupPolicy.OrdersId,
        FeedGroupPolicy.WaitlistId, FeedGroupPolicy.HostLeasesId, FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.ProductsId, FeedGroupPolicy.CollaborationRequestsId,
    ];

    private static readonly HashSet<string> TeachingGroups = [FeedGroupPolicy.ScheduleId, FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.LeasedHallsId];

    private static readonly HashSet<string> LearningGroups = [FeedGroupPolicy.EnrollmentsId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.SpacesId, FeedGroupPolicy.TrustId];
}
