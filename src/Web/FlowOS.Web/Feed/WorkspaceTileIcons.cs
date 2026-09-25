// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Feed;

// The Workspace grid's own line-glyph set (docs/ui/pages/workspace/spec.md, mockup.html), one per
// FeedGroupPolicy id plus the page's own "disciplines" extra tile. Kept local to the Workspace feature
// rather than folded into FlowIcon.razor's shared switch: every path here exists to reproduce the
// ratified mockup exactly, not to be a general-purpose icon another surface would reach for.
//
// 13 glyphs (#5381) are verbatim Lucide (lucide.dev, MIT) path data, re-stroked to Workspace's own
// 1.6px convention via WorkspacePage.razor.css's `.ws-sq ::deep svg` rule — the geometry itself is
// unmodified from the library source, not hand-retraced. That includes "new-students", which until
// #5381 had no glyph of its own and literally reused the "clients" path (#4953's stopgap, both read
// as a two-person roster) — it now gets Lucide's own user-plus.
//
// LearningPathsId/EnrollmentsId (#6106) were added to the ring by #5241/#5246, after #5381's icon-set
// overhaul, and fell back to FallbackPath's plain dot until now. Same convention: verbatim Lucide
// route/book-open path data.
public static class WorkspaceTileIcons
{
    private static readonly Dictionary<string, string> Paths = new()
    {
        // lucide: flame
        [FeedGroupPolicy.ActualId] = "<path d=\"M12 3q1 4 4 6.5t3 5.5a1 1 0 0 1-14 0 5 5 0 0 1 1-3 1 1 0 0 0 5 0c0-2-1.5-3-1.5-5q0-2 2.5-4\"/>",
        [FeedGroupPolicy.FavoritesId] = "<path d=\"M12 4.8c1-2 3.6-2.6 5.2-1.2 1.7 1.5 1.7 4 0 6L12 14.5 6.8 9.6c-1.7-2-1.7-4.5 0-6 1.6-1.4 4.2-.8 5.2 1.2z\"/>",
        [FeedGroupPolicy.DiscoverId] = "<circle cx=\"11\" cy=\"11\" r=\"7\"/><path d=\"M16 16l5 5\"/>",
        // lucide: calendar-days
        [FeedGroupPolicy.ScheduleId] = "<path d=\"M8 2v3\"/><path d=\"M16 2v3\"/><rect x=\"3\" y=\"3\" width=\"18\" height=\"18\" rx=\"2\"/><path d=\"M3 9h18\"/><path d=\"M8 13h.01\"/><path d=\"M12 13h.01\"/><path d=\"M16 13h.01\"/><path d=\"M8 17h.01\"/><path d=\"M12 17h.01\"/><path d=\"M16 17h.01\"/>",
        [FeedGroupPolicy.SpacesId] = "<path d=\"M4 20V10l8-6 8 6v10\"/><path d=\"M9 20v-6h6v6\"/>",
        // lucide: building-2
        [FeedGroupPolicy.StudioId] = "<path d=\"M10 12h4\"/><path d=\"M10 8h4\"/><path d=\"M14 21v-3a2 2 0 0 0-4 0v3\"/><path d=\"M6 10H4a2 2 0 0 0-2 2v7a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V9a2 2 0 0 0-2-2h-2\"/><path d=\"M6 21V5a2 2 0 0 1 2-2h8a2 2 0 0 1 2 2v16\"/>",
        [FeedGroupPolicy.PaymentsId] = "<rect x=\"3.5\" y=\"6.5\" width=\"17\" height=\"12\" rx=\"1.8\"/><path d=\"M3.5 10.5h17\"/><path d=\"M7 15h3\"/>",
        // lucide: users
        [FeedGroupPolicy.ClientsId] = "<path d=\"M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2\"/><path d=\"M16 3.128a4 4 0 0 1 0 7.744\"/><path d=\"M22 21v-2a4 4 0 0 0-3-3.87\"/><circle cx=\"9\" cy=\"7\" r=\"4\"/>",
        // lucide: user-plus
        [FeedGroupPolicy.NewStudentsId] = "<path d=\"M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2\"/><circle cx=\"9\" cy=\"7\" r=\"4\"/><path d=\"M19 8v6\"/><path d=\"M22 11h-6\"/>",
        // lucide: calendar-clock
        [FeedGroupPolicy.SlotsId] = "<path d=\"M16 14v2.2l1.6 1\"/><path d=\"M16 2v3\"/><path d=\"M21 7.338V5a2 2 0 00-2-2H5a2 2 0 00-2 2v14a2 2 0 002 2h2.338\"/><path d=\"M3 9h5.859\"/><path d=\"M8 2v3\"/><circle cx=\"16\" cy=\"16\" r=\"6\"/>",
        // lucide: calendar-check
        [FeedGroupPolicy.BookingsId] = "<path d=\"M8 2v3\"/><path d=\"M16 2v3\"/><path d=\"M3 9h18\"/><path d=\"m9 15 2 2 4-4\"/><rect x=\"3\" y=\"3\" width=\"18\" height=\"18\" rx=\"2\"/>",
        // lucide: list
        [FeedGroupPolicy.WaitlistId] = "<path d=\"M3 5h.01\"/><path d=\"M3 12h.01\"/><path d=\"M3 19h.01\"/><path d=\"M8 5h13\"/><path d=\"M8 12h13\"/><path d=\"M8 19h13\"/>",
        [FeedGroupPolicy.OrdersId] = "<path d=\"M4 7h16l-1.5 11.5a1.6 1.6 0 01-1.6 1.4H7.1a1.6 1.6 0 01-1.6-1.4L4 7z\"/><path d=\"M8.5 7V5.5a3.5 3.5 0 017 0V7\"/>",
        [FeedGroupPolicy.ProductsId] = "<path d=\"M12 3l8 4.4v9.2L12 21l-8-4.4V7.4L12 3z\"/><path d=\"M4.4 7.6L12 12l7.6-4.4M12 12v9\"/>",
        [FeedGroupPolicy.MembershipsId] = "<rect x=\"3.5\" y=\"6.5\" width=\"17\" height=\"12\" rx=\"2\"/><path d=\"M3.5 10.5h17\"/><circle cx=\"7.5\" cy=\"14.5\" r=\"1\"/>",
        // lucide: tag
        [FeedGroupPolicy.MembershipPlansId] = "<path d=\"M12.586 2.586A2 2 0 0 0 11.172 2H4a2 2 0 0 0-2 2v7.172a2 2 0 0 0 .586 1.414l8.704 8.704a2.426 2.426 0 0 0 3.42 0l6.58-6.58a2.426 2.426 0 0 0 0-3.42z\"/><circle cx=\"7.5\" cy=\"7.5\" r=\".5\" fill=\"currentColor\"/>",
        // lucide: file-text
        [FeedGroupPolicy.ContentId] = "<path d=\"M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z\"/><path d=\"M14 2v5a1 1 0 0 0 1 1h5\"/><path d=\"M10 9H8\"/><path d=\"M16 13H8\"/><path d=\"M16 17H8\"/>",
        // lucide: route — Teacher/Host-facing «Шляхи», right after «Сторінки» matching FeedGroupPolicy's
        // Teacher/HostRankOrder placement (#5243).
        [FeedGroupPolicy.LearningPathsId] = "<circle cx=\"6\" cy=\"19\" r=\"3\"/><path d=\"M9 19h8.5a3.5 3.5 0 0 0 0-7h-11a3.5 3.5 0 0 1 0-7H15\"/><circle cx=\"18\" cy=\"5\" r=\"3\"/>",
        // lucide: book-open — Student-facing «Навчання», right after «Шляхи» matching FeedGroupPolicy's
        // rank placement (#5246); also the Student ring's own rank, right after «Актуальне».
        [FeedGroupPolicy.EnrollmentsId] = "<path d=\"M12 5v16\"/><path d=\"M20.001 19A2 2 0 0022 17V5a2 2 0 00-1.999-2L16 3.002A5 5 0 0012 5a5 5 0 00-4-2H4a2 2 0 00-2 2v12a2 2 0 001.999 2H8a5 5 0 014 2 5 5 0 014-2z\"/>",
        // lucide: mail — #6266: non-bell on purpose, since the header bell already owns the bell shape
        // for the INCOMING signal; this cell is the studio's OUTBOUND log («Повідомлення»).
        [FeedGroupPolicy.NotificationsId] = "<path d=\"m22 7-8.991 5.727a2 2 0 0 1-2.009 0L2 7\"/><rect x=\"2\" y=\"4\" width=\"20\" height=\"16\" rx=\"2\"/>",
        [FeedGroupPolicy.AchievementsId] = "<circle cx=\"12\" cy=\"9\" r=\"5.2\"/><path d=\"M8.7 13.6L7 21l5-2.6L17 21l-1.7-7.4\"/>",
        // lucide: id-card
        [FeedGroupPolicy.PractitionersId] = "<path d=\"M16 10h2\"/><path d=\"M16 14h2\"/><path d=\"M6.17 15a3 3 0 0 1 5.66 0\"/><circle cx=\"9\" cy=\"11\" r=\"2\"/><rect x=\"2\" y=\"5\" width=\"20\" height=\"14\" rx=\"2\"/>",
        // lucide: key-round
        [FeedGroupPolicy.HostLeasesId] = "<path d=\"M2.586 17.414A2 2 0 0 0 2 18.828V21a1 1 0 0 0 1 1h3a1 1 0 0 0 1-1v-1a1 1 0 0 1 1-1h1a1 1 0 0 0 1-1v-1a1 1 0 0 1 1-1h.172a2 2 0 0 0 1.414-.586l.814-.814a6.5 6.5 0 1 0-4-4z\"/><circle cx=\"16.5\" cy=\"7.5\" r=\".5\" fill=\"currentColor\"/>",
        // lucide: door-open — a hall a venue has opened to you, the receiving end of the key above
        [FeedGroupPolicy.LeasedHallsId] = "<path d=\"M13 4h3a2 2 0 0 1 2 2v14\"/><path d=\"M2 20h3\"/><path d=\"M13 20h9\"/><path d=\"M10 12v.01\"/><path d=\"M13 4.562v16.157a1 1 0 0 1-1.242.97L5 20V5.562a2 2 0 0 1 1.515-1.94l4-1A2 2 0 0 1 13 4.561Z\"/>",
        // lucide: send — a request that has gone out and not come back
        [FeedGroupPolicy.CollaborationRequestsId] = "<path d=\"M14.536 21.686a.5.5 0 0 0 .937-.024l6.5-19a.496.496 0 0 0-.635-.635l-19 6.5a.5.5 0 0 0-.024.937l7.93 3.18a2 2 0 0 1 1.112 1.11z\"/><path d=\"m21.854 2.147-10.94 10.939\"/>",
        // lucide: crown
        [FeedGroupPolicy.ProUpgradeId] = "<path d=\"M11.562 3.266a.5.5 0 0 1 .876 0L15.39 8.87a1 1 0 0 0 1.516.294L21.183 5.5a.5.5 0 0 1 .798.519l-2.834 10.246a1 1 0 0 1-.956.734H5.81a1 1 0 0 1-.957-.734L2.02 6.02a.5.5 0 0 1 .798-.519l4.276 3.664a1 1 0 0 0 1.516-.294z\"/><path d=\"M5 21h14\"/>",
        // lucide: graduation-cap — the one genuinely-unsurfaced Student extra (#5335 review), see WorkspacePage.razor.
        ["disciplines"] = "<path d=\"M21.42 10.922a1 1 0 0 0-.019-1.838L12.83 5.18a2 2 0 0 0-1.66 0L2.6 9.08a1 1 0 0 0 0 1.832l8.57 3.908a2 2 0 0 0 1.66 0z\"/><path d=\"M22 10v6\"/><path d=\"M6 12.5V16a6 3 0 0 0 12 0v-3.5\"/>",
    };

    private static readonly string FallbackPath = "<circle cx=\"12\" cy=\"12\" r=\"1.4\" fill=\"currentColor\" stroke=\"none\"/>";

    public static MarkupString For(string id) =>
        new($"<svg viewBox=\"0 0 24 24\">{(Paths.TryGetValue(id, out var path) ? path : FallbackPath)}</svg>");
}
