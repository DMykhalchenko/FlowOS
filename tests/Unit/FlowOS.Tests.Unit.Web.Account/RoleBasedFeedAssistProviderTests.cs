using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #1782 — the one assist mapping source (component-canon §6a). Verifies each defined (role, group)
// combination, the null contract for undefined ones, and the EndOfFeed single-card rule.
public sealed class RoleBasedFeedAssistProviderTests
{
    private readonly IFeedAssistProvider _provider = new RoleBasedFeedAssistProvider();

    [Fact]
    public void StudentActual_Empty_HasOneCardAndChangeDisciplinesLink()
    {
        var set = _provider.GetAssist(FeedRole.Student, FeedGroupPolicy.ActualId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        // #1886 catalog: role-expansion (become host/teacher) dropped — only «Знайти заняття» remains.
        Assert.Single(set!.Cards);
        Assert.NotNull(set.InlineLink);
        // #2374 — the settings-ring Disciplines tab (header gear's surface), NOT the standalone
        // onboarding-gate route (/me/settings/disciplines), which is a different UI reserved for #1746.
        Assert.Equal("/me/settings?active=disciplines", set.InlineLink!.NavigateTo);
        Assert.All(set.Cards, c => Assert.False(string.IsNullOrWhiteSpace(c.NavigateTo)));
    }

    // #6647 — «Бронювання» is empty for a teacher with no bookable classes; the cards are «Розклад»'s
    // create-class pair, not «Нове бронювання» (that form books into the viewer's studio).
    [Fact]
    public void Bookings_Empty_OffersTheCreateClassPair_NotABookingForm()
    {
        var set = _provider.GetAssist(FeedRole.Bookings, FeedGroupPolicy.BookingsId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        Assert.Equal(["/admin/schedule/new", "/practitioner/events/new"], set!.Cards.Select(c => c.NavigateTo));
        Assert.Null(set.InlineLink);
        Assert.DoesNotContain(set.Cards, c => c.NavigateTo == "/admin/bookings/new");
    }

    [Fact]
    public void PractitionerSchedule_Empty_HasThreeCards()
    {
        var set = _provider.GetAssist(FeedRole.Teacher, FeedGroupPolicy.ScheduleId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        // #1886 catalog: «Профіль» (setup) dropped — join-studio + create-class remain.
        // #6479 adds a third: create a venue-less one-off event.
        Assert.Equal(3, set!.Cards.Count);
        Assert.Null(set.InlineLink);
        Assert.Contains(set.Cards, c => c.NavigateTo == "/practitioner/events/new");
    }

    [Fact]
    public void HostStudio_Empty_HasTwoCards()
    {
        var set = _provider.GetAssist(FeedRole.Host, FeedGroupPolicy.StudioId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        Assert.Equal(2, set!.Cards.Count);
    }

    // #2798 — a creator's «Актуальне» empty state must speak to a creator (create a class / join a studio),
    // not the student «find practitioners». Same next-move as «Розклад»/«Студія», so it reuses those cards.
    [Fact]
    public void TeacherActual_Empty_HasCreatorCards_NotStudentDiscover()
    {
        var set = _provider.GetAssist(FeedRole.Teacher, FeedGroupPolicy.ActualId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        // #6479 adds a third card: create a venue-less one-off event (no studio required).
        Assert.Equal(3, set!.Cards.Count);
        Assert.Null(set.InlineLink); // no «change disciplines» — that is the student's move
        Assert.Contains(set.Cards, c => c.NavigateTo == "/admin/schedule/new"); // create a class
        Assert.Contains(set.Cards, c => c.NavigateTo == "/practitioner/events/new"); // venue-less event
    }

    // #6479 — a Host is already a studio account, so the venue-less card (meant for a practitioner
    // with no studio, or one who wants a one-off session outside any studio) is never offered to them.
    [Theory]
    [InlineData(FeedGroupPolicy.ActualId)]
    [InlineData(FeedGroupPolicy.StudioId)]
    public void HostSets_NeverOfferTheVenuelessCard(string groupId)
    {
        var set = _provider.GetAssist(FeedRole.Host, groupId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        Assert.DoesNotContain(set!.Cards, c => c.NavigateTo == "/practitioner/events/new");
    }

    [Fact]
    public void HostActual_Empty_HasCreatorCards()
    {
        var set = _provider.GetAssist(FeedRole.Host, FeedGroupPolicy.ActualId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        Assert.Equal(2, set!.Cards.Count);
        Assert.Contains(set.Cards, c => c.NavigateTo == "/admin/schedule/new");
    }

    // #6502 — this cell is the Teacher's own student roster; there is no other Teacher-facing
    // destination to send a genuinely-empty NewStudents to. The former card here pointed at the
    // Host-only /admin/crm route ([Authorize(Policy = StudioStaff)]), 403ing every Teacher who
    // reached it. Falls through to the generic empty message instead of offering a dead-end card.
    [Fact]
    public void SecondaryFeed_Empty_OffersNoCard_NeverPointsAtTheHostOnlyCrm()
    {
        var set = _provider.GetAssist(FeedRole.NewStudents, FeedGroupPolicy.NewStudentsId, FeedAssistContext.Empty);

        Assert.Null(set);
    }

    // #6296 — «Запити» and «Оренда приміщень» fold into «Студії». Both sub-views' bound FeedGroup carries the
    // PARENT's id (StudioRelationsId), never their own former id — the same shape the «Вільні»/ScheduleId
    // arm above already established for #6295's fold — so both role arms must key on the parent id, not
    // the (now retired) CollaborationRequestsId/LeasedHallsId consts.
    [Theory]
    [InlineData(FeedRole.CollaborationRequests)]
    [InlineData(FeedRole.LeasedHalls)]
    public void StudioRelationsSubView_Empty_OffersFindSpace(FeedRole role)
    {
        var set = _provider.GetAssist(role, FeedGroupPolicy.StudioRelationsId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        var card = Assert.Single(set!.Cards);
        Assert.Equal("/practitioner/find-space", card.NavigateTo);
    }

    // The retired ids must no longer resolve anything — a group id is never both the parent's and a
    // former sub-view's own, or this arm and the merged one above would silently double-match.
    [Theory]
    [InlineData(FeedRole.CollaborationRequests, FeedGroupPolicy.CollaborationRequestsId)]
    [InlineData(FeedRole.LeasedHalls, FeedGroupPolicy.LeasedHallsId)]
    public void RetiredSubViewId_NoLongerResolvesAssist(FeedRole role, string retiredGroupId)
    {
        Assert.Null(_provider.GetAssist(role, retiredGroupId, FeedAssistContext.Empty));
    }

    [Theory]
    [InlineData(FeedRole.Student, FeedGroupPolicy.ActualId)]
    [InlineData(FeedRole.Teacher, FeedGroupPolicy.ScheduleId)]
    [InlineData(FeedRole.Host, FeedGroupPolicy.StudioId)]
    public void EndOfFeed_EventFeeds_ReturnNull(FeedRole role, string groupId)
    {
        // #1955 — end-of-feed is terminus-only (the feed is finite): no assist card at the tail.
        Assert.Null(_provider.GetAssist(role, groupId, FeedAssistContext.EndOfFeed));
    }

    [Fact]
    public void EndOfFeed_NewStudentsRelationshipFeed_HasNoTailSlot()
    {
        // The NewStudents feed renders its own greet UI; it never requests an end-of-feed assist.
        Assert.Null(_provider.GetAssist(FeedRole.NewStudents, FeedGroupPolicy.NewStudentsId, FeedAssistContext.EndOfFeed));
    }

    // #2500 — Discover is hard-filtered by the student's disciplines, so an empty Discover has exactly
    // one cause and one move: the chosen practices are too narrow. It must NOT fall through to the
    // generic «порожньо» message, which would make a filtered feed look like a broken one — and leave
    // the student no way to tell the difference.
    [Fact]
    public void Discover_Empty_OffersToWidenTheDisciplines()
    {
        var set = _provider.GetAssist(FeedRole.Discover, FeedGroupPolicy.DiscoverId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        var card = Assert.Single(set.Cards);
        Assert.Equal("/me/settings?active=disciplines", card.NavigateTo);
    }

    // #2724 — «Практики» is hard-filtered by the practices the STUDIO welcomes, exactly as Discover is by
    // the student's own. It had no entry in this table at all, so it fell through to the generic «nothing
    // in your feed yet» — which says "there are no practitioners", when the truth is "none of the practices
    // you welcome". The rule was already written for Discover (#2500) and simply never carried across.
    [Fact]
    public void Practitioners_Empty_SaysItIsTheStudiosPracticesThatFilter_AndLinksToThem()
    {
        var set = _provider.GetAssist(FeedRole.Practitioners, FeedGroupPolicy.PractitionersId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        var card = Assert.Single(set.Cards);
        Assert.Equal("/admin/settings/disciplines", card.NavigateTo);
    }

    // #2733 — «Обране» (Favorites) had no entry at all, so an empty one fell through to the generic
    // «nothing in your feed yet» message — the only student ring cell with zero next-action. It is
    // literally "people/studios you follow" (#2412), so the fix is the same card Actual's own empty
    // state already uses: go find someone in Discover.
    [Fact]
    public void Favorites_Empty_OffersToGoToDiscover()
    {
        var set = _provider.GetAssist(FeedRole.Favorites, FeedGroupPolicy.FavoritesId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        var card = Assert.Single(set.Cards);
        Assert.Equal("/discover", card.NavigateTo);
    }

    // #2781 — an empty «Обране» has two causes and the assist must say which. Follows nobody (or unknown)
    // → the «find practitioners» card; follows people who are quiet → a distinct message that does NOT
    // tell an already-subscribed student to go find more.
    [Theory]
    [InlineData(FeedEmptyReason.Unknown, "FeedAssist.Student.FindTitle")]
    [InlineData(FeedEmptyReason.NoSources, "FeedAssist.Student.FindTitle")]
    [InlineData(FeedEmptyReason.HasSourcesButQuiet, "FeedAssist.Favorites.QuietTitle")]
    public void Favorites_Empty_CardDependsOnReason(FeedEmptyReason reason, string expectedTitleKey)
    {
        var set = _provider.GetAssist(FeedRole.Favorites, FeedGroupPolicy.FavoritesId, FeedAssistContext.Empty, reason);

        var card = Assert.Single(set!.Cards);
        Assert.Equal(expectedTitleKey, card.TitleKey);
        // Both cases still point at Discover — the difference is the MESSAGE, not the destination.
        Assert.Equal("/discover", card.NavigateTo);
    }

    [Theory]
    [InlineData(FeedRole.Student, FeedGroupPolicy.ScheduleId)]   // student never owns schedule
    // #2798 — (Teacher|Host, ActualId) are now DEFINED (creator «Актуальне» empty assist), tested above.
    [InlineData(FeedRole.Teacher, "unknown-group")]
    [InlineData(FeedRole.Student, "")]
    public void UndefinedCombination_ReturnsNull(FeedRole role, string groupId)
    {
        Assert.Null(_provider.GetAssist(role, groupId, FeedAssistContext.Empty));
        Assert.Null(_provider.GetAssist(role, groupId, FeedAssistContext.EndOfFeed));
    }

    // #4757 — the owner asked for these two quick-action cards to show only title + detail, with no
    // small kicker label above them ("Дія" / "Співпраця").
    [Fact]
    public void PractitionerSchedule_Cards_HaveNoContextKicker()
    {
        var set = _provider.GetAssist(FeedRole.Teacher, FeedGroupPolicy.ScheduleId, FeedAssistContext.Empty);

        Assert.NotNull(set);
        Assert.All(set!.Cards, c => Assert.Empty(c.ContextKey));
    }

    [Fact]
    public void AllCards_NavigateTowardNamedDestination()
    {
        // TRC-IA-NAV-001 — never a «← Back»; every assist route is a forward, absolute path.
        // #6502 — NewStudents/NewStudentsId dropped from this list: it now legitimately returns null
        // (see SecondaryFeed_Empty_OffersNoCard_NeverPointsAtTheHostOnlyCrm above).
        var sets = new[]
        {
            _provider.GetAssist(FeedRole.Student, FeedGroupPolicy.ActualId, FeedAssistContext.Empty),
            _provider.GetAssist(FeedRole.Teacher, FeedGroupPolicy.ScheduleId, FeedAssistContext.Empty),
            _provider.GetAssist(FeedRole.Host, FeedGroupPolicy.StudioId, FeedAssistContext.Empty),
        };

        foreach (var set in sets)
        {
            Assert.NotNull(set);
            Assert.All(set!.Cards, c => Assert.StartsWith("/", c.NavigateTo));
        }
    }
}
