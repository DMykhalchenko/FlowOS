using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #2846 — the public class-calendar read for the anonymous discovery calendar: BookingOpen slots in the
// window with capacity + confirmed-booking count. DRAFT is internal and must never surface publicly, and
// a cancelled class is not offered either (#9201).
public sealed class GetPublicClassCalendarHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly HallId Space = HallId.New();

    private static ScheduleSlot NewSlot(string title)
        => ScheduleSlot.Create(Tenant, title, new TimeRange(Now.AddHours(1), Now.AddHours(2)), 10, "Hatha", Space);

    [Fact]
    public async Task ExcludesDraftAndCancelled_IncludesOpen_AndCarriesBookedCount()
    {
        var draft = NewSlot("Secret draft");                                // stays Draft — internal

        var open = NewSlot("Morning Hatha");
        open.OpenBooking();                                                 // BookingOpen

        var cancelled = NewSlot("Cancelled Yin");
        cancelled.OpenBooking();
        cancelled.Cancel("studio_closed", Now);                            // Cancelled

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(draft, default);
        await repo.AddAsync(open, default);
        await repo.AddAsync(cancelled, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            id => Task.FromResult(id == open.Id.Value ? 4 : 0),            // 4 confirmed on the open slot
            default);

        Assert.DoesNotContain(result, s => s.Title == "Secret draft");
        Assert.DoesNotContain(result, s => s.Id == cancelled.Id.Value);
        Assert.Single(result);

        var openResult = result.Single(s => s.Id == open.Id.Value);
        Assert.Equal(PublicClassStatus.Open, openResult.Status);
        Assert.Equal(10, openResult.Capacity);
        Assert.Equal(4, openResult.BookedCount);                          // view derives Available = 6
    }

    // #7673 (D52-X10 Q3) — a confidential class reports no count of the registered on the public calendar: the whole capacity is free while any seat is left, none when it is full.
    [Theory]
    [InlineData(4, 0)]
    [InlineData(9, 0)]
    [InlineData(10, 10)]
    public async Task AConfidentialClass_ReportsNoCountOfTheRegistered(int confirmed, int expectedBooked)
    {
        var slot = ScheduleSlot.Create(Tenant, "Група підтримки", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 10, "Hatha", Space, ownedBy: SlotOwner.Practitioner(new BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid())));
        slot.OpenBooking();
        slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(slot, default);

        var result = await new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors())
            .HandleAsync(new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)), _ => Task.FromResult(confirmed), default);

        var row = Assert.Single(result);
        Assert.True(row.Confidential);
        Assert.Equal(expectedBooked, row.BookedCount);
    }

    // #3391 — the page cannot show what the read does not return: the price is carried through as the raw
    // nullable, priced and unpriced alike (the view decides that null and 0 both read as free).
    // #12660 — the class's own first-class offer reaches the listing, so the classes page draws the figure the booking charges.
    [Fact]
    public async Task CarriesTheClassesOwnFirstClassOffer_AndNoneWhenItOffersNothing()
    {
        var percent = ScheduleSlot.Create(Tenant, "Hatha", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 10, "Hatha", Space, priceKopecks: 35_000);
        percent.SetPaymentTerms(PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.OfPercent(40)), hasBookings: false);
        percent.OpenBooking();
        var free = ScheduleSlot.Create(Tenant, "Nidra", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 10, "Hatha", Space, priceKopecks: 35_000);
        free.SetPaymentTerms(PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.Free), hasBookings: false);
        free.OpenBooking();
        var none = NewSlot("Open mat");
        none.OpenBooking();
        var repo = new FakeScheduleSlotRepository();
        foreach (var slot in new[] { percent, free, none })
            await repo.AddAsync(slot, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)), _ => Task.FromResult(0), default);

        var p = result.Single(r => r.Id == percent.Id.Value);
        Assert.Equal(("Percent", (byte)40), (p.TrialOfferKind, p.TrialOfferPercent));
        Assert.Equal("Free", result.Single(r => r.Id == free.Id.Value).TrialOfferKind);
        Assert.Equal("None", result.Single(r => r.Id == none.Id.Value).TrialOfferKind);
    }

    [Fact]
    public async Task CarriesThePriceThrough_PricedAndUnpricedAlike()
    {
        var priced = ScheduleSlot.Create(Tenant, "Iyengar", new TimeRange(Now.AddHours(1), Now.AddHours(2)),
            10, "Iyengar", Space, priceKopecks: 88_800);
        priced.OpenBooking();

        var unpriced = NewSlot("Open practice");                            // no price ever set
        unpriced.OpenBooking();

        var free = ScheduleSlot.Create(Tenant, "Intro evening", new TimeRange(Now.AddHours(1), Now.AddHours(2)),
            10, "Hatha", Space, priceKopecks: 0);
        free.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(priced, default);
        await repo.AddAsync(unpriced, default);
        await repo.AddAsync(free, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Equal(88_800, result.Single(s => s.Id == priced.Id.Value).PriceKopecks);
        Assert.Null(result.Single(s => s.Id == unpriced.Id.Value).PriceKopecks);
        Assert.Equal(0, result.Single(s => s.Id == free.Id.Value).PriceKopecks);
    }

    [Fact]
    public async Task WindowScoped_TenantScoped()
    {
        var inWindow = NewSlot("In window");
        inWindow.OpenBooking();

        var otherTenant = ScheduleSlot.Create(new TenantId(Guid.NewGuid()), "Other tenant",
            new TimeRange(Now.AddHours(1), Now.AddHours(2)), 10, "Hatha", Space);
        otherTenant.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(inWindow, default);
        await repo.AddAsync(otherTenant, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Single(result);
        Assert.Equal("In window", result[0].Title);                       // other tenant's slot never appears
    }

    // #3884 — the public og:image/twitter:image source: a slot's own cover image, or its hall's photo, or
    // nothing. The hall lookup must not override a cover image that is already set.
    [Fact]
    public async Task ImageUrl_PrefersOwnCoverImage_OverHallPhoto()
    {
        var withCover = ScheduleSlot.Create(Tenant, "Sunrise flow", new TimeRange(Now.AddHours(1), Now.AddHours(2)),
            10, "Hatha", Space, coverImageUrl: "/media/slot-cover");
        withCover.OpenBooking();

        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20, photoUrl: "/media/hall-photo");
        await halls.AddAsync(hall, default);

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(withCover, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), halls, new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Equal("/media/slot-cover", result.Single().ImageUrl);
    }

    // #5446 — the studio's own class blurb reaches the public discovery/booking surfaces for the first
    // time; the projection must carry it straight through from the aggregate.
    [Fact]
    public async Task Description_PassesThrough_FromScheduleSlot()
    {
        var described = ScheduleSlot.Create(Tenant, "Sunrise flow", new TimeRange(Now.AddHours(1), Now.AddHours(2)),
            10, "Hatha", Space, description: "A gentle morning practice for all levels.");
        described.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(described, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Equal("A gentle morning practice for all levels.", result.Single().Description);
    }

    [Fact]
    public async Task Description_IsNull_WhenTheSlotHasNone()
    {
        var undescribed = NewSlot("No blurb");
        undescribed.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(undescribed, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Null(result.Single().Description);
    }

    [Fact]
    public async Task ImageUrl_FallsBackToHallPhoto_WhenSlotHasNoCoverImage()
    {
        var hall = Hall.Create(Tenant, "Studio A", 20, photoUrl: "/media/hall-photo");
        var halls = new FakeHallRepository();
        await halls.AddAsync(hall, default);

        var noCover = ScheduleSlot.Create(Tenant, "Evening flow", new TimeRange(Now.AddHours(1), Now.AddHours(2)),
            10, "Hatha", hall.Id);                                         // no coverImageUrl set
        noCover.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(noCover, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), halls, new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Equal("/media/hall-photo", result.Single().ImageUrl);
    }

    [Fact]
    public async Task ImageUrl_IsNull_WhenNeitherSlotNorHallHaveOne()
    {
        var bare = NewSlot("No image anywhere");
        bare.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(bare, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Null(result.Single().ImageUrl);
    }

    // #5454 — the filter row's read contract: InstructorId, Discipline (the raw slug — the view resolves
    // the display label), and HallName all carry straight through with no new query.

    [Fact]
    public async Task InstructorId_PassesThrough_AlongsideInstructorName()
    {
        var instructor = StudioInstructor.Create(Tenant, "Ada Lovelace");
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, default);

        var slot = ScheduleSlot.Create(Tenant, "Vinyasa flow", new TimeRange(Now.AddHours(1), Now.AddHours(2)),
            10, "Vinyasa", Space, instructorId: instructor.Id);
        slot.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(slot, default);

        var handler = new GetPublicClassCalendarHandler(repo, instructors, new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        var projected = result.Single();
        Assert.Equal(instructor.Id.Value, projected.InstructorId);
        Assert.Equal("Ada Lovelace", projected.InstructorName);
    }

    [Fact]
    public async Task InstructorId_IsNull_WhenTheSlotHasNoInstructor()
    {
        var bare = NewSlot("No teacher assigned");
        bare.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(bare, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Null(result.Single().InstructorId);
    }

    [Fact]
    public async Task Discipline_PassesThrough_AsTheRawSlug()
    {
        var slot = NewSlot("Morning Hatha"); // NewSlot's discipline is "Hatha"
        slot.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(slot, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Equal("Hatha", result.Single().Discipline);
    }

    [Fact]
    public async Task HallName_PassesThrough_ResolvedFromTheSameHallLookup()
    {
        var hall = Hall.Create(Tenant, "Studio A", 20);
        var halls = new FakeHallRepository();
        await halls.AddAsync(hall, default);

        var slot = ScheduleSlot.Create(Tenant, "Evening flow", new TimeRange(Now.AddHours(1), Now.AddHours(2)),
            10, "Hatha", hall.Id);
        slot.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(slot, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), halls, new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Equal("Studio A", result.Single().HallName);
    }

    // #5470 code review — HallId is the stable filter key alongside HallName (two halls in the same
    // tenant can share a display name; Hall.Create/Update enforce no uniqueness on it), same reasoning
    // as InstructorId alongside InstructorName.
    [Fact]
    public async Task HallId_PassesThrough_AlongsideHallName()
    {
        var hall = Hall.Create(Tenant, "Studio A", 20);
        var halls = new FakeHallRepository();
        await halls.AddAsync(hall, default);

        var slot = ScheduleSlot.Create(Tenant, "Evening flow", new TimeRange(Now.AddHours(1), Now.AddHours(2)),
            10, "Hatha", hall.Id);
        slot.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(slot, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), halls, new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Equal(hall.Id.Value, result.Single().HallId);
    }

    [Fact]
    public async Task HallName_IsNull_WhenTheSlotHasNoHall()
    {
        // NewSlot always carries Space (a hall) — build one with none instead.
        var noHall = ScheduleSlot.Create(Tenant, "Outdoor session", new TimeRange(Now.AddHours(1), Now.AddHours(2)),
            10, "Hatha", hallId: null);
        noHall.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(noHall, default);

        var handler = new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors());
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Null(result.Single().HallName);
        Assert.Null(result.Single().HallId);
    }
}
