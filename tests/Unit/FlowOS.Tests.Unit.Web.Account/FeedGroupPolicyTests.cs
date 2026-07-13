using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class FeedGroupPolicyTests
{
    [Fact]
    public void Resolve_StudentOnly_YieldsActualDiscoverFavorites()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student]);

        // Актуальне stays first so it remains the default active group (§6a); Discover (#1986) then the
        // single «Обране» follow-lens (#2412 — consolidated «Мої вчителі»+«Мої студії») follow it.
        Assert.Equal(
            [FeedGroupPolicy.ActualId, FeedGroupPolicy.DiscoverId, FeedGroupPolicy.FavoritesId],
            groups.Select(g => g.Id).ToArray());
        Assert.Equal(FeedRole.Student, groups[0].Role);
        Assert.Equal(FeedRole.Discover, groups[1].Role);
        Assert.Equal(FeedRole.Favorites, groups[2].Role);
        Assert.False(groups[2].AllowsCreate);
    }

    [Fact]
    public void Resolve_Teacher_YieldsScheduleWithCreate()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Teacher]);

        // Schedule · Spaces (#2322, unclaimed-slots «Простори») · NewStudents · Payments (#2326, «Оплати»)
        // · Achievements (#2506, «Досягнення» — the folded /admin/gamification screen).
        Assert.Equal(13, groups.Count);
        Assert.Equal(FeedGroupPolicy.ScheduleId, groups[0].Id);
        Assert.True(groups[0].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.SpacesId, groups[1].Id);
        Assert.False(groups[1].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.NewStudentsId, groups[2].Id);
        Assert.False(groups[2].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.PaymentsId, groups[3].Id);
        Assert.False(groups[3].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.AchievementsId, groups[4].Id);
        Assert.False(groups[4].AllowsCreate);
        // «Сторінки» (#2510) — AllowsCreate stays false: the cell has its own create trigger to the editor
        // form, not the CreateMenu's event-creation sheet.
        Assert.Equal(FeedGroupPolicy.ContentId, groups[5].Id);
        Assert.False(groups[5].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.ProductsId, groups[6].Id);
        Assert.False(groups[6].AllowsCreate);
        // «Сповіщення» is HOST-only (#2514): the retired page gated on FlowOSRoles.Host, and the fold must
        // not quietly widen who can see — or send — a studio's client notifications.
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.NotificationsId);
        // «Черга» (#2517) is on BOTH practitioner facets: a teacher running a full class needs to see who
        // is waiting for it.
        Assert.Equal(FeedGroupPolicy.WaitlistId, groups[7].Id);
        Assert.Equal(FeedGroupPolicy.OrdersId, groups[8].Id);
        Assert.Equal(FeedGroupPolicy.MembershipsId, groups[9].Id);
        // «Практики» is HOST-only (#2543), for the same reason «Сповіщення» is: the retired
        // /admin/practitioners page gated on Host, and a fold must not quietly widen who can invite on the
        // studio's behalf. A teacher never sees the cell.
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.PractitionersId);
        Assert.Equal(FeedGroupPolicy.SlotsId, groups[10].Id);
        Assert.Equal(FeedGroupPolicy.BookingsId, groups[11].Id);
        // #2540 — «Клієнти», the thirteenth and last fold. The only management cell that ALLOWS CREATE:
        // a roster is where "add one" is an everyday next-move (a walk-in signs up at the desk).
        Assert.Equal(FeedGroupPolicy.ClientsId, groups[12].Id);
        Assert.True(groups[12].AllowsCreate);
    }

    [Fact]
    public void Resolve_Host_YieldsStudioWithCreate()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Host]);

        // Studio · Payments (#2326, «Оплати») · Achievements (#2506, «Досягнення») — both practitioner
        // facets can hold the two tenant-scoped cells.
        Assert.Equal(13, groups.Count);
        Assert.Equal(FeedGroupPolicy.StudioId, groups[0].Id);
        Assert.True(groups[0].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.PaymentsId, groups[1].Id);
        Assert.False(groups[1].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.AchievementsId, groups[2].Id);
        Assert.False(groups[2].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.ContentId, groups[3].Id);
        Assert.False(groups[3].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.ProductsId, groups[4].Id);
        Assert.False(groups[4].AllowsCreate);
        // «Сповіщення» (#2514) is HOST-ONLY — see the teacher test, which must NOT have it.
        Assert.Equal(FeedGroupPolicy.NotificationsId, groups[5].Id);
        Assert.False(groups[5].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.WaitlistId, groups[6].Id);
        Assert.False(groups[6].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.OrdersId, groups[7].Id);
        Assert.False(groups[7].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.MembershipsId, groups[8].Id);
        Assert.False(groups[8].AllowsCreate);
        // «Практики» (#2543) is HOST-only, like «Сповіщення» and like the /admin/practitioners page it
        // replaces: a fold must not quietly widen who can invite on the studio's behalf.
        Assert.Equal(FeedGroupPolicy.PractitionersId, groups[9].Id);
        Assert.False(groups[9].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.SlotsId, groups[10].Id);
        Assert.False(groups[10].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.BookingsId, groups[11].Id);
        Assert.False(groups[10].AllowsCreate);
    }

    [Fact]
    public void Resolve_TeacherAndHost_YieldsPaymentsOnce()
    {
        // FeedGroupPolicy.Resolve is a pure function callable with any role combination — FeedPage's own
        // ResolveRoles never actually mixes Teacher+Host in one call (roles never mix, #2061/#2072), but
        // this guards the resolver itself: Payments must not be duplicated when both facet roles are
        // present at once (#2326 — a per-facet-block Add would have yielded two "payments" descriptors).
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Teacher, FlowOSRoles.Host]);

        Assert.Single(groups, g => g.Id == FeedGroupPolicy.PaymentsId);
        // «Досягнення» is resolved through the same single OR conditional, for the same reason (#2506).
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.AchievementsId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.ContentId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.ProductsId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.WaitlistId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.OrdersId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.MembershipsId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.SlotsId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.BookingsId);
    }

    [Fact]
    public void Resolve_AllFacets_YieldsCanonicalOrder()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host]);

        Assert.Equal(
            [FeedGroupPolicy.ActualId, FeedGroupPolicy.DiscoverId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.ScheduleId, FeedGroupPolicy.SpacesId, FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.StudioId, FeedGroupPolicy.PaymentsId, FeedGroupPolicy.AchievementsId, FeedGroupPolicy.ContentId, FeedGroupPolicy.ProductsId, FeedGroupPolicy.NotificationsId, FeedGroupPolicy.WaitlistId, FeedGroupPolicy.OrdersId, FeedGroupPolicy.MembershipsId, FeedGroupPolicy.PractitionersId, FeedGroupPolicy.SlotsId, FeedGroupPolicy.BookingsId, FeedGroupPolicy.ClientsId],
            groups.Select(g => g.Id).ToArray());
    }

    [Fact]
    public void Resolve_NoFacetRoles_YieldsEmpty()
    {
        Assert.Empty(FeedGroupPolicy.Resolve([]));
    }
}
