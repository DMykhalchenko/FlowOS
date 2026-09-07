// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Feed;

// The Workspace grid's own line-glyph set (docs/ui/pages/workspace/spec.md, mockup.html) — thin
// mono-line paths traced from the owner-approved Artifact iteration, one per FeedGroupPolicy id plus
// the page's own "disciplines" extra tile. Kept local to the Workspace feature rather than folded into
// FlowIcon.razor's shared switch: every path here exists to reproduce the ratified mockup exactly, not
// to be a general-purpose icon another surface would reach for.
//
// "new-students" (#4953) has no mockup glyph — the spec/mockup were written before that cell was
// restored to the Teacher ring, so it reuses the "clients" path (both are a two-person roster) rather
// than inventing new, unratified line art.
public static class WorkspaceTileIcons
{
    private static readonly Dictionary<string, string> Paths = new()
    {
        [FeedGroupPolicy.ActualId] = "<circle cx=\"12\" cy=\"12\" r=\"8.4\"/><path d=\"M12 7.5v5l3.2 2\"/>",
        [FeedGroupPolicy.FavoritesId] = "<path d=\"M12 4.8c1-2 3.6-2.6 5.2-1.2 1.7 1.5 1.7 4 0 6L12 14.5 6.8 9.6c-1.7-2-1.7-4.5 0-6 1.6-1.4 4.2-.8 5.2 1.2z\"/>",
        [FeedGroupPolicy.DiscoverId] = "<circle cx=\"11\" cy=\"11\" r=\"7\"/><path d=\"M16 16l5 5\"/>",
        [FeedGroupPolicy.ScheduleId] = "<rect x=\"4\" y=\"5.5\" width=\"16\" height=\"14\" rx=\"1.6\"/><path d=\"M4 10h16M8 3.5v3M16 3.5v3\"/>",
        [FeedGroupPolicy.SpacesId] = "<path d=\"M4 20V10l8-6 8 6v10\"/><path d=\"M9 20v-6h6v6\"/>",
        [FeedGroupPolicy.StudioId] = "<circle cx=\"9\" cy=\"8.5\" r=\"3\"/><path d=\"M3.5 20c1-4.2 11-4.2 12 0\"/><path d=\"M17.5 8h5M20 5.5v5\"/>",
        [FeedGroupPolicy.PaymentsId] = "<rect x=\"3.5\" y=\"6.5\" width=\"17\" height=\"12\" rx=\"1.8\"/><path d=\"M3.5 10.5h17\"/><path d=\"M7 15h3\"/>",
        [FeedGroupPolicy.ClientsId] = "<circle cx=\"9\" cy=\"8.5\" r=\"3\"/><path d=\"M3 20c1-4.2 11-4.2 12 0\"/><circle cx=\"18\" cy=\"9.5\" r=\"2.2\"/>",
        [FeedGroupPolicy.NewStudentsId] = "<circle cx=\"9\" cy=\"8.5\" r=\"3\"/><path d=\"M3 20c1-4.2 11-4.2 12 0\"/><circle cx=\"18\" cy=\"9.5\" r=\"2.2\"/>",
        [FeedGroupPolicy.SlotsId] = "<rect x=\"4\" y=\"4\" width=\"7\" height=\"7\" rx=\"1.3\"/><rect x=\"13\" y=\"4\" width=\"7\" height=\"7\" rx=\"1.3\"/><rect x=\"4\" y=\"13\" width=\"7\" height=\"7\" rx=\"1.3\"/><rect x=\"13\" y=\"13\" width=\"7\" height=\"7\" rx=\"1.3\"/>",
        [FeedGroupPolicy.BookingsId] = "<path d=\"M20 6L9 17l-5-5\"/>",
        [FeedGroupPolicy.WaitlistId] = "<circle cx=\"12\" cy=\"12\" r=\"8.4\"/><path d=\"M12 7.8v4.6l3.6 1.8\"/><path d=\"M4 4l2 2M20 4l-2 2\"/>",
        [FeedGroupPolicy.OrdersId] = "<path d=\"M4 7h16l-1.5 11.5a1.6 1.6 0 01-1.6 1.4H7.1a1.6 1.6 0 01-1.6-1.4L4 7z\"/><path d=\"M8.5 7V5.5a3.5 3.5 0 017 0V7\"/>",
        [FeedGroupPolicy.ProductsId] = "<path d=\"M12 3l8 4.4v9.2L12 21l-8-4.4V7.4L12 3z\"/><path d=\"M4.4 7.6L12 12l7.6-4.4M12 12v9\"/>",
        [FeedGroupPolicy.MembershipsId] = "<rect x=\"3.5\" y=\"6.5\" width=\"17\" height=\"12\" rx=\"2\"/><path d=\"M3.5 10.5h17\"/><circle cx=\"7.5\" cy=\"14.5\" r=\"1\"/>",
        [FeedGroupPolicy.MembershipPlansId] = "<path d=\"M6 4h9l3 3v13H6z\"/><path d=\"M15 4v3h3\"/><path d=\"M9 12h6M9 15.5h6M9 8.5h3\"/>",
        [FeedGroupPolicy.ContentId] = "<rect x=\"4\" y=\"4\" width=\"16\" height=\"16\" rx=\"2\"/><path d=\"M8 9h8M8 12.5h8M8 16h5\"/>",
        [FeedGroupPolicy.NotificationsId] = "<path d=\"M12 3.5c-3 0-5 2.3-5 5.4v3.4L5.2 15.6h13.6L17 12.3V8.9c0-3.1-2-5.4-5-5.4z\"/><path d=\"M9.8 18.4a2.3 2.3 0 004.4 0\"/>",
        [FeedGroupPolicy.AchievementsId] = "<circle cx=\"12\" cy=\"9\" r=\"5.2\"/><path d=\"M8.7 13.6L7 21l5-2.6L17 21l-1.7-7.4\"/>",
        [FeedGroupPolicy.PractitionersId] = "<circle cx=\"8.5\" cy=\"8\" r=\"2.6\"/><circle cx=\"16\" cy=\"9.2\" r=\"2.2\"/><path d=\"M3 19c.7-3.6 4-5.4 6.7-5.2M21 19c-.5-2.8-2.6-4.4-4.9-4.6\"/>",
        [FeedGroupPolicy.HostLeasesId] = "<path d=\"M4 10h16M4 10a2 2 0 012-2h12a2 2 0 012 2M8 6v3M16 6v3M4 10v8a2 2 0 002 2h12a2 2 0 002-2v-8\"/><path d=\"M9.5 15h5\"/>",
        [FeedGroupPolicy.ProUpgradeId] = "<path d=\"M12 3l2.4 5.1 5.6.5-4.3 3.8 1.3 5.5-4.9-3-4.9 3 1.3-5.5-4.3-3.8 5.6-.5z\"/>",
        // The one genuinely-unsurfaced Student extra (#5335 review) — see WorkspacePage.razor.
        ["disciplines"] = "<path d=\"M12 3l7.5 7.5-8 8-7.5-7.5V3.5z\"/><circle cx=\"8.4\" cy=\"7.6\" r=\"1.1\" fill=\"currentColor\" stroke=\"none\"/>",
    };

    private static readonly string FallbackPath = "<circle cx=\"12\" cy=\"12\" r=\"1.4\" fill=\"currentColor\" stroke=\"none\"/>";

    public static MarkupString For(string id) =>
        new($"<svg viewBox=\"0 0 24 24\">{(Paths.TryGetValue(id, out var path) ? path : FallbackPath)}</svg>");
}
