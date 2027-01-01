using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;

namespace FlowOS.Tests.Component;

// #3704 — the decisions behind /s/{Slug} (#3629). The client answers two questions the page cannot ask
// again: WHO is owed a page at all, and WHICH classes a stranger sees (every one of the window, #9278). Both are invisible in a
// rendered card — a page that quietly stopped showing classes, or one that showed a suspended studio,
// renders without error either way.
//
// Every negative here carries its control in the SAME test: an assertion that something is absent passes
// for every reason it could be absent, including a client that returned nothing at all.
public sealed class StudioPublicHomeClientTests
{
    private const string Slug = "syntez";

    [Fact]
    public async Task ActiveTenant_ReturnsThePage_WithTheStudioContactFieldsMappedOneToOne()
    {
        using var harness = Build(ActiveTenant());

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Equal("Синтез", page.Name);
        Assert.Equal(Slug, page.Slug);
        // Street and locality are two separate lines on the page and are trivially swappable in a mapping.
        Assert.Equal("вул. Прикладна, 1", page.StreetAddress);
        Assert.Equal("Київ", page.AddressLocality);
        Assert.Equal("+380501234567", page.Telephone);
    }

    // One tenant instance, one harness: only Status changes between the two calls, so a page that appears
    // and then does not cannot be explained by a different fixture.
    [Theory]
    [InlineData(TenantStatus.Suspended)]
    [InlineData(TenantStatus.Deactivated)]
    public async Task InactiveTenant_ReturnsNull_WhileTheSameTenantActiveReturnedAPage(TenantStatus status)
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);

        Assert.NotNull(await harness.Client.GetAsync(Slug, CancellationToken.None));

        var now = DateTimeOffset.UtcNow;
        if (status == TenantStatus.Suspended)
            tenant.Suspend("test", "unpaid subscription", now);
        else
            tenant.Deactivate("test", "studio closed down", now);

        Assert.Null(await harness.Client.GetAsync(Slug, CancellationToken.None));
    }

    // #14026 — the door to the shop stands only over a shelf anybody can see: the shop page's own rule. One space, one harness, so each «no» has its «yes» beside it.
    [Fact]
    public async Task TheShopDoorStands_OnlyWhileThePublicShelfHasSomething()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);
        harness.IsPro = true;

        Assert.False((await harness.Client.GetAsync(Slug, CancellationToken.None))!.HasShop);

        var mat = Product.Create(tenant.Id, "Килимок", "Інвентар", 90_000, 3);
        harness.Products.Add(mat);
        Assert.True((await harness.Client.GetAsync(Slug, CancellationToken.None))!.HasShop);

        harness.IsPro = false;
        Assert.False((await harness.Client.GetAsync(Slug, CancellationToken.None))!.HasShop);

        harness.IsPro = true;
        mat.MarkUnavailable();
        Assert.False((await harness.Client.GetAsync(Slug, CancellationToken.None))!.HasShop);
    }

    // D32-K-E3 (DEC-292, #7532) — the one exception to the single null: a SUSPENDED space is told to its visitor. The read carries the name and the contacts the home already shows; it has no field for a reason.
    // Each negative carries its control — the same tenant, active, answers no status; suspended, it does.
    [Fact]
    public async Task SuspendedTenant_ReturnsItsStatus_WithTheNameAndThePublicContactsOnly_WhileTheSameTenantActiveReturnsNone()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);
        Assert.Null(await harness.Client.GetSpaceStatusAsync(Slug, CancellationToken.None));

        tenant.Suspend("test", "unpaid subscription", new DateTimeOffset(2026, 11, 24, 9, 0, 0, TimeSpan.Zero));

        var status = await harness.Client.GetSpaceStatusAsync(Slug, CancellationToken.None);

        Assert.NotNull(status);
        Assert.Equal(("Синтез", "+380501234567", "вул. Прикладна, 1", "Київ"), (status.Name, status.Telephone, status.StreetAddress, status.AddressLocality));
        // The reason the owner typed must not be reachable from what the visitor gets.
        Assert.DoesNotContain("unpaid", System.Text.Json.JsonSerializer.Serialize(status), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["AddressLocality", "AddressNote", "Name", "StreetAddress", "Telephone"], typeof(PublicSpaceStatus).GetProperties().Select(p => p.Name).Order());
    }

    [Fact]
    public async Task DeactivatedTenantAndUnknownSlug_HaveNoStatus_TheyStayThePublic404()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);
        tenant.Deactivate("test", "studio closed down", new DateTimeOffset(2026, 11, 24, 9, 0, 0, TimeSpan.Zero));

        Assert.Null(await harness.Client.GetSpaceStatusAsync(Slug, CancellationToken.None));
        Assert.Null(await harness.Client.GetSpaceStatusAsync("nobody", CancellationToken.None));
    }

    [Fact]
    public async Task UnknownSlug_ReturnsNull_WhileTheKnownOneOnTheSameHarnessReturnsAPage()
    {
        using var harness = Build(ActiveTenant());

        Assert.Null(await harness.Client.GetAsync("no-such-studio", CancellationToken.None));
        Assert.NotNull(await harness.Client.GetAsync(Slug, CancellationToken.None));
    }

    // A blank slug is refused before the lookup, not by it. Asserting only the null would pass for a client
    // that asked the repository and got nothing back, so the control is that a real slug DOES reach it.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task BlankSlug_ReturnsNullWithoutAskingTheTenantRepository(string slug)
    {
        using var harness = Build(ActiveTenant());

        Assert.Null(await harness.Client.GetAsync(slug, CancellationToken.None));
        await harness.Tenants.DidNotReceiveWithAnyArgs().FindBySlugAsync(default!, default);

        Assert.NotNull(await harness.Client.GetAsync(Slug, CancellationToken.None));
        await harness.Tenants.ReceivedWithAnyArgs(1).FindBySlugAsync(default!, default);
    }

    // Seeded out of order on purpose: a client that returned the repository's order would pass an ordered fixture.
    // #9278 — and every class of the window comes through: the seven-day strip reads its days from this list, so a
    // cap at five emptied every day after the fifth class.
    [Fact]
    public async Task Upcoming_CarriesEveryClassOfTheWindow_ByStartAscending()
    {
        var tenant = ActiveTenant();
        var now = DateTimeOffset.UtcNow;
        var hoursOut = new[] { 5, 1, 7, 3, 2, 6, 4 };
        var slots = hoursOut.Select(h => Slot(tenant.Id, now.AddHours(h))).ToList();

        using var harness = Build(tenant, slots);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        var shown = page.UpcomingSlots.Select(s => s.StartUtc).ToList();
        Assert.Equal(7, shown.Count);
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }.Select(h => now.AddHours(h)), shown);
    }

    // The window is the same fourteen days /s/{Slug}/classes draws from — the front door and the class list
    // disagreeing about what is «open right now» is the defect this pins.
    [Fact]
    public async Task Upcoming_IsDrawnFromAFourteenDayWindowStartingNow()
    {
        using var harness = Build(ActiveTenant());

        var before = DateTimeOffset.UtcNow;
        Assert.NotNull(await harness.Client.GetAsync(Slug, CancellationToken.None));
        var after = DateTimeOffset.UtcNow;

        Assert.NotNull(harness.WindowFrom);
        Assert.NotNull(harness.WindowTo);
        Assert.InRange(harness.WindowFrom.Value, before, after);
        Assert.Equal(TimeSpan.FromDays(14), harness.WindowTo.Value - harness.WindowFrom.Value);
    }

    [Fact]
    public async Task FullSlot_IsAbsent_WhileASlotWithOneFreePlaceIsShown()
    {
        var tenant = ActiveTenant();
        var now = DateTimeOffset.UtcNow;
        var full = Slot(tenant.Id, now.AddHours(1), capacity: 5);
        var oneFree = Slot(tenant.Id, now.AddHours(2), capacity: 5);

        using var harness = Build(tenant, [full, oneFree], confirmed: new Dictionary<Guid, int>
        {
            [full.Id.Value] = 5,
            [oneFree.Id.Value] = 4,
        });

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        var shown = Assert.Single(page.UpcomingSlots);
        Assert.Equal(oneFree.Id.Value, shown.Id);
        Assert.Equal(1, shown.Available);

        // The occupancy question must be asked for THIS studio: counting another tenant's confirmations
        // would read as free places here and open a class that is full.
        Assert.All(harness.CountedForTenants, id => Assert.Equal(tenant.Id, id));
        Assert.Equal(2, harness.CountedForTenants.Count);
    }

    // #5030 — the studio front door showed no price at all on its upcoming-classes row: one navigation
    // later, /s/{Slug}/book/{SlotId} showed the same slot's price. AvailableSlotDto now carries it.
    [Fact]
    public async Task Upcoming_CarriesThePricedSlotsPrice_AndTheUnpricedSlotsNull()
    {
        var tenant = ActiveTenant();
        var now = DateTimeOffset.UtcNow;
        var priced = Slot(tenant.Id, now.AddHours(1), priceKopecks: 35_000);
        var free = Slot(tenant.Id, now.AddHours(2));

        using var harness = Build(tenant, [priced, free]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        var pricedRow = page.UpcomingSlots.Single(s => s.Id == priced.Id.Value);
        var freeRow = page.UpcomingSlots.Single(s => s.Id == free.Id.Value);
        Assert.Equal(35_000, pricedRow.PriceKopecks);
        Assert.Null(freeRow.PriceKopecks);
    }

    [Fact]
    public async Task Teachers_MapThroughWithTheirLinkAndAvatar()
    {
        var tenant = ActiveTenant();
        var linked = StudioInstructor.Create(tenant.Id, "Маргарита", "/media/marharyta.jpg");
        var actor = new PlatformActorId(Guid.NewGuid());
        linked.LinkActor(actor);
        var unlinked = StudioInstructor.Create(tenant.Id, "Олена");
        unlinked.SetShowOnPublicPage(true, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));

        using var harness = Build(tenant, roster: [linked, unlinked]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Equal(2, page.Teachers.Count);

        var first = page.Teachers[0];
        Assert.Equal(linked.Id.Value, first.Id);
        Assert.Equal("Маргарита", first.DisplayName);
        Assert.Equal(actor.Value, first.LinkedActorId);
        Assert.Equal("/media/marharyta.jpg", first.AvatarUrl);

        var second = page.Teachers[1];
        Assert.Equal("Олена", second.DisplayName);
        Assert.Null(second.LinkedActorId);
        Assert.Null(second.AvatarUrl);
    }

    [Fact]
    public async Task Teachers_ListAnUnlinkedInstructorOnlyWhenTheHostSwitchedHerOn()
    {
        var tenant = ActiveTenant();
        var shown = StudioInstructor.Create(tenant.Id, "Олена");
        shown.SetShowOnPublicPage(true, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));
        var hidden = StudioInstructor.Create(tenant.Id, "Ганна");
        var linked = StudioInstructor.Create(tenant.Id, "Маргарита");
        linked.LinkActor(new PlatformActorId(Guid.NewGuid()));

        using var harness = Build(tenant, roster: [shown, hidden, linked]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Equal(["Олена", "Маргарита"], page.Teachers.Select(t => t.DisplayName).Order(StringComparer.Ordinal).Reverse());
        Assert.Null(page.Teachers.Single(t => t.DisplayName == "Олена").LinkedActorId);
        Assert.Null(page.Teachers.Single(t => t.DisplayName == "Олена").ProfileSlug);
        Assert.Equal(2, page.TeacherCount);
    }

    [Fact]
    public async Task TheCounters_AreZeroSafe_WhenTheSpaceHasNoPlansNoHallsNoTeachers()
    {
        var tenant = ActiveTenant();

        using var harness = Build(tenant);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Equal(0, page.PlanCount);
        Assert.Equal(0, page.HallCount);
        Assert.Equal(0, page.TeacherCount);
        Assert.Equal(tenant.OperatingMode, page.OperatingMode);
    }

    // #5537 — a LINKED teacher's face is the PERSON'S (#2681 «одне обличчя»), and this client had no
    // source for it: it passed StudioInstructor.AvatarUrl straight through, which is the photo a studio
    // uploads by hand for a PLACEHOLDER (#3336). All four rows live in ONE harness so no outcome here can
    // be explained by a fixture that never built the other kind of teacher.
    //
    //   linked + own face          -> the person's, and it OUTRANKS the tenant-side copy
    //   linked + no own face       -> the tenant-side copy still shows (control: the fallback survived)
    //   unlinked + tenant-side     -> unchanged (control: the placeholder path is untouched)
    //   unlinked + nothing         -> null, i.e. the generated initial disc (control: null is reachable)
    [Fact]
    public async Task LinkedTeachers_ShowThePersonsOwnFace_AndPlaceholdersKeepTheirUploadedOne()
    {
        var tenant = ActiveTenant();

        var linkedWithFace = StudioInstructor.Create(tenant.Id, "Маргарита", "/media/tenant-side-copy.jpg");
        var faceOwner = new PlatformActorId(Guid.NewGuid());
        linkedWithFace.LinkActor(faceOwner);

        var linkedWithoutFace = StudioInstructor.Create(tenant.Id, "Ірина", "/media/iryna-by-the-studio.jpg");
        linkedWithoutFace.LinkActor(new PlatformActorId(Guid.NewGuid()));

        var placeholderWithPhoto = StudioInstructor.Create(tenant.Id, "Олена", "/media/olena.jpg");
        placeholderWithPhoto.SetShowOnPublicPage(true, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));
        var placeholderWithout = StudioInstructor.Create(tenant.Id, "Ганна");
        placeholderWithout.SetShowOnPublicPage(true, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));

        using var harness = Build(
            tenant,
            roster: [linkedWithFace, linkedWithoutFace, placeholderWithPhoto, placeholderWithout],
            personAvatars: new Dictionary<Guid, string> { [faceOwner.Value] = "person-owned-ref" });

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Equal(4, page.Teachers.Count);

        // The defect this issue is about: before #5537 this row carried the tenant-side copy, and if the
        // studio had never uploaded one it carried nothing at all while /p/{slug} showed the face.
        Assert.Equal("/media/person-owned-ref", page.Teachers[0].AvatarUrl);

        Assert.Equal("/media/iryna-by-the-studio.jpg", page.Teachers[1].AvatarUrl);
        Assert.Equal("/media/olena.jpg", page.Teachers[2].AvatarUrl);
        Assert.Null(page.Teachers[3].AvatarUrl);
    }

    // The person-avatar seam is asked ONCE for every linked actor, not once per row — GetManyAsync exists
    // for exactly this (#2681), and a per-row lookup here would be one query per teacher on an anonymous
    // page. Asserted on the call, because a correct-looking result is reachable either way.
    [Fact]
    public async Task ThePersonAvatarSeam_IsAskedOncePerPage_ForEveryLinkedActorAtOnce()
    {
        var tenant = ActiveTenant();
        var first = StudioInstructor.Create(tenant.Id, "Маргарита");
        var firstActor = new PlatformActorId(Guid.NewGuid());
        first.LinkActor(firstActor);
        var second = StudioInstructor.Create(tenant.Id, "Ірина");
        var secondActor = new PlatformActorId(Guid.NewGuid());
        second.LinkActor(secondActor);
        var placeholder = StudioInstructor.Create(tenant.Id, "Олена");

        using var harness = Build(tenant, roster: [first, second, placeholder]);

        await harness.Client.GetAsync(Slug, CancellationToken.None);

        await harness.PersonAvatars.Received(1).GetManyAsync(
            Arg.Is<IReadOnlyCollection<PlatformActorId>>(ids =>
                ids.Count == 2 && ids.Contains(firstActor) && ids.Contains(secondActor)),
            Arg.Any<CancellationToken>());
    }

    // A roster of nothing but placeholders must not reach the seam at all: there is no actor to ask about,
    // and a call with an empty list is a round-trip bought for nothing.
    [Fact]
    public async Task ThePersonAvatarSeam_IsNotAskedAtAll_WhenNoTeacherIsLinked()
    {
        var tenant = ActiveTenant();
        var placeholder = StudioInstructor.Create(tenant.Id, "Олена", "/media/olena.jpg");
        placeholder.SetShowOnPublicPage(true, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));

        using var harness = Build(tenant, roster: [placeholder]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        // The control for the negative: the row still resolved, so "never asked" cannot be explained by a
        // client that returned nothing.
        Assert.Equal("/media/olena.jpg", Assert.Single(page!.Teachers).AvatarUrl);
        await harness.PersonAvatars.DidNotReceiveWithAnyArgs()
            .GetManyAsync(default!, default);
    }

    // #3728 — a teacher linked to an ACTIVE practitioner profile carries its slug, so the page can link
    // to `/p/{slug}`. Three rows in one harness so "no slug" cannot be explained by a fixture that never
    // built a linked teacher at all — the unlinked and Draft rows are the controls.
    [Fact]
    public async Task Teachers_CarryTheProfileSlug_OnlyWhenTheLinkedProfileIsActive()
    {
        var tenant = ActiveTenant();

        var activeInstructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        var activeActor = new PlatformActorId(Guid.NewGuid());
        activeInstructor.LinkActor(activeActor);
        var activeProfile = PractitionerProfile.Create(activeActor, "Тестова Практикиня");
        activeProfile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Wood));
        activeProfile.Activate();

        var draftInstructor = StudioInstructor.Create(tenant.Id, "Ірина");
        var draftActor = new PlatformActorId(Guid.NewGuid());
        draftInstructor.LinkActor(draftActor);
        var draftProfile = PractitionerProfile.Create(draftActor, "Ірина Коваль");

        var unlinkedInstructor = StudioInstructor.Create(tenant.Id, "Олена");
        unlinkedInstructor.SetShowOnPublicPage(true, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));

        using var harness = Build(
            tenant,
            roster: [activeInstructor, draftInstructor, unlinkedInstructor],
            profiles: new Dictionary<Guid, PractitionerProfile> { [activeActor.Value] = activeProfile, [draftActor.Value] = draftProfile });

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Equal(3, page.Teachers.Count);
        Assert.Equal(activeProfile.Slug.Value, page.Teachers[0].ProfileSlug);
        Assert.Null(page.Teachers[1].ProfileSlug);
        Assert.Null(page.Teachers[2].ProfileSlug);
    }

    // A studio with no roster yet is an ordinary state on launch day, not an error: the page renders
    // without the «хто веде» region rather than failing on a null.
    [Fact]
    public async Task EmptyRoster_IsAnEmptyList_NotNull()
    {
        using var harness = Build(ActiveTenant());

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Empty(page.Teachers);
        Assert.Empty(page.UpcomingSlots);
    }

    // #3745 — the booking-acceptance gate is read straight off the SAME tenant this client already loads,
    // not a second lookup that could disagree with it.
    [Fact]
    public async Task GatedTenant_ReportsClosedWithTheSameOpensAtDate()
    {
        var tenant = ActiveTenant();
        var opensAt = DateTimeOffset.UtcNow.AddDays(10);
        tenant.SetBookingOpensAt(opensAt);
        using var harness = Build(tenant);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.False(page.IsBookingOpen);
        Assert.Equal(opensAt, page.BookingOpensAtUtc);
    }

    // #3813 — flagged in review (#3809): the gate having already PASSED was untested. IsBookingOpen must
    // flip true, but BookingOpensAtUtc keeps reporting the (now past) date rather than going null — the
    // page's «Простір відкривається …» banner (StudioPublicHomePage.razor:125) reads `!IsBookingOpen` to
    // decide whether to show at all, so this is the exact transition where that sentence disappears.
    [Fact]
    public async Task GateAlreadyPassed_ReportsOpen_ButStillCarriesThePastDate()
    {
        var tenant = ActiveTenant();
        var opensAt = DateTimeOffset.UtcNow.AddDays(-1);
        tenant.SetBookingOpensAt(opensAt);
        using var harness = Build(tenant);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.True(page.IsBookingOpen);
        Assert.Equal(opensAt, page.BookingOpensAtUtc);
    }

    // Control: a tenant nobody gated (every tenant that predates #3745) must report open with no date,
    // exactly the shape every pre-existing test above already asserts implicitly by never checking it.
    [Fact]
    public async Task UngatedTenant_ReportsOpen()
    {
        using var harness = Build(ActiveTenant());

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.True(page.IsBookingOpen);
        Assert.Null(page.BookingOpensAtUtc);
    }

    // #3740 — the region reads GetMembershipPlansQuery(TenantId, ActiveOnly: true), i.e. the repository's
    // OWN active-only method, never the all-plans one the admin catalog (#3731) uses. A withdrawn plan
    // must never reach this page, so the control below seeds one alongside an active plan in the SAME
    // fixture — an "active only" assertion that never seeded an inactive plan would pass for a client
    // that ignored ActiveOnly entirely.
    [Fact]
    public async Task Plans_OnlyActiveOnesAreReturned()
    {
        var tenant = ActiveTenant();
        var active = MembershipPlan.Create(tenant.Id, "Абонемент 8", 8, false, 60, 560000);
        var withdrawn = MembershipPlan.Create(tenant.Id, "Знятий абонемент", 4, false, 30, 320000);
        withdrawn.Deactivate();

        using var harness = Build(tenant, plans: [active, withdrawn]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        var shown = Assert.Single(page.Plans);
        Assert.Equal(active.Id.Value, shown.Id);
    }

    // A studio that has not authored any plans yet is an ordinary state (spec → Required states — the
    // region renders nothing), not an error: the client hands back an empty list, not null.
    [Fact]
    public async Task NoPlans_IsAnEmptyList_NotNull()
    {
        using var harness = Build(ActiveTenant());

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Empty(page.Plans);
    }

    // ── #7666 / D48-A6 — Умови ──

    private static FlowOS.Modules.Platform.Domain.Places.PlaceCharacteristics Declared(
        TenantId tenant,
        IReadOnlyList<FlowOS.Modules.Platform.Domain.Places.PlaceAmenity> system,
        IReadOnlyList<FlowOS.Modules.Platform.Domain.Places.OwnAmenity>? own = null)
    {
        var place = FlowOS.Modules.Platform.Domain.Places.PlaceCharacteristics.Create(tenant);
        place.SetAmenities(system, own ?? [], "owner", DateTimeOffset.UtcNow);
        return place;
    }

    [Fact]
    public async Task Conditions_ANeverDeclaredPlace_ReadsAsNull_NotAnEmptyRegion()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Null(page.Conditions);
    }

    [Fact]
    public async Task Conditions_AreGroupedByTheCatalogue_AndAccessibilityListsWhatIsMissing()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);
        harness.Place = Declared(
            tenant.Id,
            [
                FlowOS.Modules.Platform.Domain.Places.PlaceAmenity.WithHours("power.generator", 6),
                FlowOS.Modules.Platform.Domain.Places.PlaceAmenity.Plain("access.step_free"),
            ]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        var conditions = Assert.IsType<StudioPublicConditions>(page!.Conditions);
        Assert.Equal(["safety", "access"], conditions.Groups.Select(g => g.Key));
        var safety = conditions.Groups[0];
        Assert.Equal(6, Assert.Single(safety.Items).Hours);
        Assert.Empty(safety.Missing);
        var access = conditions.Groups[1];
        Assert.Equal("access.step_free", Assert.Single(access.Items).Key);
        Assert.Single(access.Missing);
    }

    [Fact]
    public async Task Conditions_NothingDeclaredAboutAccess_NeverSaysWhatAccessLacks()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);
        // The owner ticked only a generator and wrote one own amenity with no group: nothing about access.
        harness.Place = Declared(
            tenant.Id,
            [FlowOS.Modules.Platform.Domain.Places.PlaceAmenity.WithHours("power.generator", 6)],
            [FlowOS.Modules.Platform.Domain.Places.OwnAmenity.Create("Кіт Барсик", null)]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        var groups = page!.Conditions!.Groups;
        // Control: the group list is there and holds what was declared, so «no access group» is a statement
        // about access and not about a region that failed to compose.
        Assert.Contains(groups, g => g.Key == "safety");
        Assert.DoesNotContain(groups, g => g.Key == "access");
        Assert.All(groups, g => Assert.Empty(g.Missing));
        var own = groups.Last();
        Assert.Equal("own", own.Key);
        Assert.True(Assert.Single(own.Items).IsOwn);
    }

    [Fact]
    public async Task Conditions_AnOwnAmenityInTheAccessGroup_CountsAsHavingSaidSomethingAboutAccess()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);
        harness.Place = Declared(
            tenant.Id, [], [FlowOS.Modules.Platform.Domain.Places.OwnAmenity.Create("Пандус з бокового входу", "access")]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        var access = page!.Conditions!.Groups.Single(g => g.Key == "access");
        Assert.True(Assert.Single(access.Items).IsOwn);
        Assert.Equal(2, access.Missing.Count);
    }

    // #8390 — the «Умови» sheet's «Поруч» and «Під час тривоги»: the metro in metres and the shelter's rule with its threshold travel
    // to the page; a studio that declared none of it reads as an empty list, not as a null that a caller must guess about.
    [Fact]
    public async Task Nearby_AndTheShelterRule_TravelToThePage()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);
        var place = Declared(
            tenant.Id,
            [FlowOS.Modules.Platform.Domain.Places.PlaceAmenity.Shelter(
                "safety.shelter", "підвал", 2, FlowOS.Modules.Platform.Domain.Places.ShelterAlarmOutcome.PauseAndShelter, null, 60)]);
        place.SetNearby(
            [FlowOS.Modules.Platform.Domain.Places.PlaceNearby.AtDistance(FlowOS.Modules.Platform.Domain.Places.PlaceNearbyKind.Metro, 400)],
            "owner", DateTimeOffset.UtcNow);
        harness.Place = place;

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        var metro = Assert.Single(page!.NearbyOrEmpty);
        Assert.Equal(("Metro", 400), (metro.Kind, metro.Metres));
        var shelter = page.Conditions!.Groups.SelectMany(g => g.Items).Single(i => i.Key == "safety.shelter");
        Assert.Equal("PauseAndShelter", shelter.ShelterOutcome);
        Assert.Equal(60, shelter.ShelterTransferAfterMinutes);
        Assert.True(page.HasConditionsSheet);
    }

    [Fact]
    public async Task Nearby_ForAPlaceThatDeclaredNone_IsEmpty_AndTheSheetFollowsTheAmenities()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);
        harness.Place = Declared(tenant.Id, [FlowOS.Modules.Platform.Domain.Places.PlaceAmenity.WithHours("power.generator", 6)]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.Empty(page!.NearbyOrEmpty);
        Assert.True(page.HasConditionsSheet);
    }

    [Fact]
    public async Task Conditions_AnOwnAmenityWhoseGroupLeftTheCatalogue_IsDrawnInOwn_NotLost()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant);
        harness.Place = Declared(
            tenant.Id, [], [FlowOS.Modules.Platform.Domain.Places.OwnAmenity.Create("Стара група", "retired-group")]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        var own = Assert.Single(page!.Conditions!.Groups);
        Assert.Equal("own", own.Key);
        Assert.Equal("Стара група", Assert.Single(own.Items).Name);
    }

    // #5453 — Gallery. GalleryImages is not a stored tenant field (unlike Teachers/Plans, which read
    // their own aggregates); it is composed from the tenant's Hall.PhotoUrl, the one photographic asset a
    // studio already publishes about itself. A hall with no photo contributes nothing — the control below
    // seeds one alongside a photographed hall in the SAME fixture, so "only photographed halls appear"
    // cannot be explained by a client that dropped every hall.
    [Fact]
    public async Task GalleryImages_ComesFromPhotographedHalls_AndExcludesHallsWithNoPhoto()
    {
        var tenant = ActiveTenant();
        var photographed = Hall.Create(tenant.Id, "Головний зал", 20, photoUrl: "/media/hall-main.jpg");
        var unphotographed = Hall.Create(tenant.Id, "Малий зал", 8);

        using var harness = Build(tenant, halls: [photographed, unphotographed]);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        var shown = Assert.Single(page.GalleryImagesOrEmpty);
        Assert.Equal("/media/hall-main.jpg", shown);
    }

    // A studio with no halls yet (or none photographed) is an ordinary pre-launch state, not an error —
    // the client hands back an empty list, matching the null-default the record carries for every
    // existing construction site (About/Trial/LogoRef follow the same convention).
    [Fact]
    public async Task NoPhotographedHalls_IsAnEmptyList_NotNull()
    {
        using var harness = Build(ActiveTenant());

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.NotNull(page.GalleryImages);
        Assert.Empty(page.GalleryImagesOrEmpty);
    }

    // #6793 — a teacher who RENTS the hall is shown beside the studio's own teachers. It is a display rule,
    // not roster membership (DEC-094/#6678), so the fixture holds one live renter and every way a lease can
    // fail to be live in the SAME harness: a missing renter is then explained by the lease, not by a fixture
    // that built no renters at all. The live renter is the control for the five absences.
    [Fact]
    public async Task RentingTeachers_AreOnlyThoseWithALiveLease_AndNeverJoinTheRoster()
    {
        var tenant = ActiveTenant();
        var now = DateTimeOffset.UtcNow;
        var profiles = new Dictionary<Guid, PractitionerProfile>();

        HostLease Lease(string name, DateTimeOffset from, DateTimeOffset to, Action<HostLease> shape)
        {
            var actor = new PlatformActorId(Guid.NewGuid());
            profiles[actor.Value] = ActiveProfile(actor, name);
            var lease = HostLease.Propose(tenant.Id, actor, null, from, to, 30_000, from.AddDays(-1));
            shape(lease);
            return lease;
        }

        var window = (From: now.AddDays(-5), To: now.AddDays(5));
        var leases = new List<HostLease>
        {
            Lease("Жива Орендарка", window.From, window.To, l => l.Accept(now.AddDays(-9))),
            Lease("Запропонована", window.From, window.To, _ => { }),
            Lease("Відхилена", window.From, window.To, l => l.Decline(now.AddDays(-9))),
            Lease("Відкликана", window.From, window.To, l => l.Withdraw(now.AddDays(-9))),
            Lease("Завершена", window.From, window.To, l => { l.Accept(now.AddDays(-9)); l.End("test", now.AddDays(-1)); }),
            Lease("Минула", now.AddDays(-20), now.AddDays(-2), l => l.Accept(now.AddDays(-19))),
            Lease("Майбутня", now.AddDays(2), now.AddDays(9), l => l.Accept(now.AddDays(-1))),
        };

        using var harness = Build(tenant, profiles: profiles, leases: leases);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        var renter = Assert.Single(page.RentingTeachersOrEmpty);
        Assert.Equal("Жива Орендарка", renter.DisplayName);
        Assert.Equal(profiles[renter.Id].Slug.Value, renter.ProfileSlug);
        Assert.Empty(page.Teachers);
        await harness.Leases.Received().ListForStudioAsync(tenant.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RentingTeacher_WithoutAnActiveProfile_IsNotListed_WhileAnActiveOneIs()
    {
        var tenant = ActiveTenant();
        var now = DateTimeOffset.UtcNow;
        var active = new PlatformActorId(Guid.NewGuid());
        var draft = new PlatformActorId(Guid.NewGuid());
        var profiles = new Dictionary<Guid, PractitionerProfile>
        {
            [active.Value] = ActiveProfile(active, "Активна"),
            [draft.Value] = PractitionerProfile.Create(draft, "Чернетка"),
        };
        var leases = new[] { active, draft }.Select(a =>
        {
            var l = HostLease.Propose(tenant.Id, a, null, now.AddDays(-1), now.AddDays(30), 0, now.AddDays(-2));
            l.Accept(now.AddDays(-1));
            return l;
        }).ToList();

        using var harness = Build(tenant, profiles: profiles, leases: leases);

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Equal(["Активна"], page.RentingTeachersOrEmpty.Select(t => t.DisplayName));
    }

    [Fact]
    public async Task ARenterWhoIsAlsoALinkedInstructor_IsListedOnceAsTheStudiosOwnTeacher()
    {
        var tenant = ActiveTenant();
        var now = DateTimeOffset.UtcNow;
        var actor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        instructor.LinkActor(actor);
        var lease = HostLease.Propose(tenant.Id, actor, null, now.AddDays(-1), now.AddDays(30), 0, now.AddDays(-2));
        lease.Accept(now.AddDays(-1));

        using var harness = Build(
            tenant, roster: [instructor], leases: [lease],
            profiles: new Dictionary<Guid, PractitionerProfile> { [actor.Value] = ActiveProfile(actor, "Маргарита Коваль") });

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Single(page.Teachers);
        Assert.Empty(page.RentingTeachersOrEmpty);
    }

    // A rented class has no roster instructor and a practitioner owner, so before #6793 its row named nobody.
    // The roster instructor's name still wins when there is one, and a studio-owned class with no teacher
    // stays silent — a public row never invents a name.
    [Fact]
    public async Task RentedClass_NamesItsOwner_WhileOtherRowsKeepTheirOwnRule()
    {
        var tenant = ActiveTenant();
        var start = DateTimeOffset.UtcNow.AddDays(2);
        var renterActor = new PlatformActorId(Guid.NewGuid());
        var draftActor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenant.Id, "Маргарита");

        var rented = ScheduleSlot.Create(
            tenant.Id, "Yin", new TimeRange(start, start.AddHours(1)), 10, "yoga", HallId.New(),
            ownedBy: SlotOwner.Practitioner(renterActor));
        var rentedByDraft = ScheduleSlot.Create(
            tenant.Id, "Nidra", new TimeRange(start.AddHours(2), start.AddHours(3)), 10, "yoga", HallId.New(),
            ownedBy: SlotOwner.Practitioner(draftActor));
        var studioOwned = Slot(tenant.Id, start.AddHours(4));
        var withInstructor = ScheduleSlot.Create(
            tenant.Id, "Hatha", new TimeRange(start.AddHours(6), start.AddHours(7)), 10, "yoga", HallId.New(),
            instructorId: instructor.Id);

        using var harness = Build(
            tenant, [rented, rentedByDraft, studioOwned, withInstructor], roster: [instructor],
            profiles: new Dictionary<Guid, PractitionerProfile>
            {
                [renterActor.Value] = ActiveProfile(renterActor, "Ірина Мельник"),
                [draftActor.Value] = PractitionerProfile.Create(draftActor, "Чернетка"),
            });

        var page = await harness.Client.GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(page);
        string? NameOf(string title) => page.UpcomingSlots.Single(s => s.Title == title).InstructorName;
        Assert.Equal("Ірина Мельник", NameOf("Yin"));
        Assert.Null(NameOf("Nidra"));
        Assert.Null(NameOf("Ранкова практика"));
        Assert.Equal("Маргарита", NameOf("Hatha"));
    }

    private static PractitionerProfile ActiveProfile(PlatformActorId actor, string name)
    {
        var profile = PractitionerProfile.Create(actor, name);
        profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Wood));
        profile.Activate();
        return profile;
    }

    private static Tenant ActiveTenant()
    {
        var tenant = Tenant.Create(TenantId.New(), "Синтез", Slug);
        tenant.UpdateStudioSettings(
            "test", "вул. Прикладна, 1", "Київ", "+380501234567", null,
            Tenant.DefaultTimeZoneId, null, DateTimeOffset.UtcNow);
        return tenant;
    }

    private static ScheduleSlot Slot(TenantId tenantId, DateTimeOffset start, int capacity = 10, long? priceKopecks = null) =>
        ScheduleSlot.Create(
            tenantId, "Ранкова практика", new TimeRange(start, start.AddHours(1)),
            capacity, "yoga", HallId.New(), priceKopecks: priceKopecks);

    private static Harness Build(
        Tenant tenant,
        IReadOnlyList<ScheduleSlot>? slots = null,
        IReadOnlyList<StudioInstructor>? roster = null,
        IReadOnlyDictionary<Guid, int>? confirmed = null,
        IReadOnlyDictionary<Guid, PractitionerProfile>? profiles = null,
        IReadOnlyList<MembershipPlan>? plans = null,
        IReadOnlyList<Hall>? halls = null,
        // #5537 — the faces the PEOPLE behind linked instructors own (actor id -> media ref). Defaults
        // to empty, which is the pre-#5537 world: no linked teacher has a face of their own.
        IReadOnlyDictionary<Guid, string>? personAvatars = null,
        // #6793 — the studio's own HostLeases. Defaults to none: no existing scenario has a renter.
        IReadOnlyList<HostLease>? leases = null)
        => new(tenant, slots, roster, confirmed, profiles, plans, halls, personAvatars, leases);

    // The client resolves everything it needs from a child scope (ADR-0014), so the doubles are wired
    // through a real ServiceProvider and it is handed the scope factory — the pattern StudentBookingClient
    // and EventDetailClient are tested with.
    private sealed class Harness : IDisposable
    {
        private readonly ServiceProvider _provider;

        public StudioPublicHomeClient Client { get; }
        public ITenantRepository Tenants { get; }
        public FlowOS.Web.Profile.IPersonAvatarClient PersonAvatars { get; }
        public DateTimeOffset? WindowFrom { get; private set; }
        public DateTimeOffset? WindowTo { get; private set; }
        public List<TenantId> CountedForTenants { get; } = [];
        public IHostLeaseRepository Leases { get; }

        internal const string AmenityCatalogue = """
            { "version": "v1",
              "disciplines": [ { "name": "Vinyasa", "element": "Wood" } ],
              "groups": [
                { "key": "safety", "kind": "Amenity", "nameUk": "Світло й безпека", "nameEn": "Light and safety" },
                { "key": "access", "kind": "Amenity", "nameUk": "Доступність", "nameEn": "Accessibility" } ],
              "entries": [
                { "key": "power.generator", "kind": "Amenity", "group": "safety", "nameUk": "Генератор", "nameEn": "Generator", "detail": "Hours" },
                { "key": "safety.shelter", "kind": "Amenity", "group": "safety", "nameUk": "Укриття", "nameEn": "Shelter", "detail": "Shelter" },
                { "key": "access.step_free", "kind": "Amenity", "group": "access", "nameUk": "Без сходинок", "nameEn": "Step-free" },
                { "key": "access.lift", "kind": "Amenity", "group": "access", "nameUk": "Ліфт", "nameEn": "Lift", "detail": "Floor" } ] }
            """;

        public FlowOS.Modules.Platform.Domain.Places.PlaceCharacteristics? Place { get; set; }

        // #14026 — the shelf of the space's shop: empty and not Pro unless a test says otherwise.
        public List<Product> Products { get; } = [];
        public bool IsPro { get; set; }

        public Harness(
            Tenant tenant,
            IReadOnlyList<ScheduleSlot>? slots,
            IReadOnlyList<StudioInstructor>? roster,
            IReadOnlyDictionary<Guid, int>? confirmed,
            IReadOnlyDictionary<Guid, PractitionerProfile>? profiles,
            IReadOnlyList<MembershipPlan>? plans,
            IReadOnlyList<Hall>? halls,
            IReadOnlyDictionary<Guid, string>? personAvatars,
            IReadOnlyList<HostLease>? leases)
        {
            Tenants = Substitute.For<ITenantRepository>();
            Tenants.FindBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult((string)call[0] == tenant.Slug ? tenant : null));

            var slotRepository = Substitute.For<IScheduleSlotRepository>();
            slotRepository.GetBookingOpenByDateRangeAsync(
                    Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    WindowFrom = (DateTimeOffset)call[1];
                    WindowTo = (DateTimeOffset)call[2];
                    return Task.FromResult<IReadOnlyList<ScheduleSlot>>(slots ?? []);
                });

            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>(roster ?? []));

            var hallRepository = Substitute.For<IHallRepository>();
            hallRepository.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<Hall>>(halls ?? []));

            var bookings = Substitute.For<IBookingRepository>();
            bookings.CountConfirmedForSlotAsync(
                    Arg.Any<TenantId>(), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    CountedForTenants.Add((TenantId)call[0]);
                    var slotId = ((BookingSlotId)call[1]).Value;
                    return Task.FromResult(
                        confirmed is not null && confirmed.TryGetValue(slotId, out var count) ? count : 0);
                });

            // #5537 — the person-avatar seam. Answers only for the actor ids it was given, so a test
            // that expects a face and a test that expects none differ in the FIXTURE, not in the double's
            // behaviour.
            var personAvatarClient = Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>();
            personAvatarClient
                .GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    var asked = (IReadOnlyCollection<PlatformActorId>)call[0];
                    var known = personAvatars ?? new Dictionary<Guid, string>();
                    return Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                        asked.Where(a => known.ContainsKey(a.Value))
                             .ToDictionary(a => a.Value, a => known[a.Value]));
                });

            PersonAvatars = personAvatarClient;

            var practitionerProfiles = Substitute.For<IPractitionerProfileRepository>();
            practitionerProfiles.FindByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    var actorId = ((PlatformActorId)call[0]).Value;
                    return Task.FromResult(
                        profiles is not null && profiles.TryGetValue(actorId, out var profile) ? profile : null);
                });

            var membershipPlans = Substitute.For<IMembershipPlanRepository>();
            membershipPlans.GetActiveAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<MembershipPlan>>(
                    (plans ?? []).Where(p => p.IsActive).ToList()));

            // #4903 — no test in this file exercises the trial-offer mark; a tenant with no configured
            // policy (null) is the correct default for every existing scenario here.
            var trialPolicies = Substitute.For<ITenantTrialPolicyRepository>();
            trialPolicies.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<FlowOS.Modules.Payments.Domain.Aggregates.TenantTrialPolicy?>(null));

            Leases = Substitute.For<IHostLeaseRepository>();
            Leases.ListForStudioAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<HostLease>>(leases ?? []));

            // #7666 — the place's declared amenities, read lazily so a test sets `Place` after construction.
            var places = Substitute.For<FlowOS.Modules.Platform.Application.Places.IPlaceCharacteristicsRepository>();
            places.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(_ => Task.FromResult(Place));

            var services = new ServiceCollection();
            services.AddSingleton(Substitute.For<FlowOS.Modules.Platform.Application.Tenants.IWithheldTenants>());
            services.AddScoped(_ => places);
            services.AddScoped<FlowOS.Modules.Platform.Application.Places.GetPlaceAmenitiesHandler>();
            services.AddScoped<FlowOS.Modules.Platform.Application.Places.GetPlaceConditionsHandler>();
            services.AddScoped<FlowOS.Modules.Platform.Application.Places.GetPlaceNearbyHandler>();
            services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(
                _ => FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson(AmenityCatalogue));
            services.AddScoped(_ => Tenants);
            services.AddScoped(_ => Leases);
            services.AddScoped(_ => slotRepository);
            services.AddScoped(_ => instructors);
            services.AddScoped(_ => hallRepository);
            services.AddScoped(_ => bookings);
            services.AddScoped(_ => practitionerProfiles);
            services.AddScoped(_ => personAvatarClient);
            services.AddScoped(_ => membershipPlans);
            services.AddScoped(_ => trialPolicies);
            services.AddScoped<GetAvailableSlotsHandler>();
            // #9977 — the business markup reads the disciplines the space teaches; the catalogue that names their direction is the harness's own, registered where the conditions are.
            services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Modules.Scheduling.Application.Queries.ITenantTaughtDisciplinesReader>());
            services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
            services.AddScoped<GetStudioInstructorsHandler>();
            services.AddScoped<GetMembershipPlansHandler>();
            services.AddScoped<GetTrialClassPolicyQueryHandler>();
            services.AddScoped<GetHallsHandler>();
            // #8485 — the client composes the halls the studio offers for rent; none of these tests is about them, so the offer is empty.
            services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Modules.Leasing.Application.Queries.IRentalTermsRepository>());
            services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Modules.Leasing.Application.Queries.IStudioHallDirectory>());
            services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.BuildingBlocks.Application.Entitlements.IPlanQuotaQuery>());
            services.AddScoped<FlowOS.Modules.Leasing.Application.Queries.ListOfferedHallsHandler>();

            var products = Substitute.For<IProductRepository>();
            products.GetAllByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(_ => Task.FromResult<IReadOnlyList<Product>>(Products));
            var pro = Substitute.For<FlowOS.BuildingBlocks.Application.Entitlements.IProEntitlementQuery>();
            pro.IsProAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(IsPro));
            services.AddSingleton(Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>());
            services.AddScoped(_ => products);
            services.AddScoped(_ => pro);
            services.AddScoped<GetPublicProductsQueryHandler>();

            _provider = services.BuildServiceProvider();
            Client = new StudioPublicHomeClient(_provider.GetRequiredService<IServiceScopeFactory>());
        }

        public void Dispose() => _provider.Dispose();
    }
}
