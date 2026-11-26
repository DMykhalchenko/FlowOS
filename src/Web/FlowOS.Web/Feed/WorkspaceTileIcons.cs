// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// The «Меню» grid's glyph for each tile id is a FlowIcon name, drawn by FlowIcon like every other icon (D33-I4, DEC-300):
// one set, one line weight, no second library. The ids are the ring's (FeedGroupPolicy) and the account tiles'
// (LauncherAccountTiles); the names are the meanings FlowIcon already draws. A new tile id with no row here is a test failure
// (WorkspaceTileIconsTests), not a dot on the screen.
public static class WorkspaceTileIcons
{
    private static readonly Dictionary<string, string> Names = new()
    {
        [FeedGroupPolicy.ActualId] = "feed",
        [FeedGroupPolicy.FavoritesId] = "heart",
        [FeedGroupPolicy.ScheduleId] = "schedule",
        [FeedGroupPolicy.StudioId] = "building",
        [FeedGroupPolicy.PaymentsId] = "payment",
        [FeedGroupPolicy.ClientsId] = "clients",
        [FeedGroupPolicy.NewStudentsId] = "person_add",
        [FeedGroupPolicy.BookingsId] = "bookings",
        [FeedGroupPolicy.OrdersId] = "shop",
        [FeedGroupPolicy.MembershipsId] = "membership",
        [FeedGroupPolicy.EnrollmentsId] = "cap",
        [FeedGroupPolicy.PractitionersId] = "role-teacher",
        [FeedGroupPolicy.HostLeasesId] = "key-rental",
        [FeedGroupPolicy.StudioRelationsId] = "hall-door",
        [LauncherAccountTiles.FindHallId] = "location-pin",
        [LauncherAccountTiles.ProfileId] = "profile",
        [LauncherAccountTiles.FeedbackId] = "feedback",
    };

    public static IReadOnlyCollection<string> TileIds => Names.Keys;

    public static string? NameFor(string id) => Names.GetValueOrDefault(id);
}
