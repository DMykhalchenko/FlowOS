using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #1987 — the Discover feed focuses the teacher, so the public-slots query must surface the
// instructor's linked PlatformActorId (used by the Web layer to resolve the teacher's aura + avatar).
public sealed class GetPublicOpenSlotsHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task ProjectsInstructorActorId_FromLinkedInstructor()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Tenant, "Олена");
        instructor.LinkActor(actorId);

        var slot = ScheduleSlot.CreateHistoricalFixture(Tenant, "Ранкова Хатха", new TimeRange(Now, Later), 10, "Hatha", Space, instructor.Id);
        slot.OpenBooking();

        var result = await Handle(instructors: [instructor], slots: [slot]);

        var dto = Assert.Single(result);
        Assert.Equal("Олена", dto.InstructorDisplayName);
        Assert.Equal(actorId.Value, dto.InstructorActorId);
    }

    [Fact]
    public async Task InstructorActorId_IsNull_WhenInstructorNotLinked()
    {
        var instructor = StudioInstructor.Create(Tenant, "Staff");
        var slot = ScheduleSlot.CreateHistoricalFixture(Tenant, "Open Mat", new TimeRange(Now, Later), 10, "Hatha", Space, instructor.Id);
        slot.OpenBooking();

        var result = await Handle(instructors: [instructor], slots: [slot]);

        Assert.Null(Assert.Single(result).InstructorActorId);
    }

    // #5030 — the practitioner profile's Sessions region and the discovery feed read this DTO for their
    // price display; before this it carried none at all.
    [Fact]
    public async Task ProjectsPriceKopecks_FromTheSlot_AndNullWhenUnpriced()
    {
        var priced = ScheduleSlot.CreateHistoricalFixture(Tenant, "Хатха", new TimeRange(Now, Later), 10, "Hatha", Space, priceKopecks: 35_000);
        priced.OpenBooking();
        var free = ScheduleSlot.CreateHistoricalFixture(Tenant, "Open Mat", new TimeRange(Now, Later), 10, "Hatha", Space);
        free.OpenBooking();

        var result = await Handle(instructors: [], slots: [priced, free]);

        Assert.Equal(35_000, result.Single(d => d.SlotId == priced.Id.Value).PriceKopecks);
        Assert.Null(result.Single(d => d.SlotId == free.Id.Value).PriceKopecks);
    }

    // #2500 — the student's disciplines are a HARD filter on discovery (page-canon §6c A). Until this,
    // the query took no discipline at all and did not project one, so the onboarding gate forced a
    // choice that changed nothing about what the student saw.
    [Fact]
    public async Task Disciplines_HardFilterTheResult_NotRankIt()
    {
        var yoga = OpenSlot("Ранкова Хатха", discipline: "yoga");
        var capoeira = OpenSlot("Roda", discipline: "capoeira");

        var result = await Handle(instructors: [], slots: [yoga, capoeira], disciplines: ["yoga"]);

        Assert.Equal("Ранкова Хатха", Assert.Single(result).Title);
    }

    // The followed cells («Обране», studios, tracked actors) reuse this handler and pass no discipline —
    // an explicit subscription must not be filtered by the system on the human's behalf.
    [Fact]
    public async Task NoDisciplines_LeavesTheResultUnfiltered()
    {
        var result = await Handle(
            instructors: [],
            slots: [OpenSlot("Roda", discipline: "capoeira"), OpenSlot("Open Mat", discipline: "Hatha")],
            disciplines: null);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task DisciplineMatching_IsCaseInsensitive()
    {
        var result = await Handle(
            instructors: [],
            slots: [OpenSlot("Ранкова Хатха", discipline: "Yoga")],
            disciplines: ["yoga"]);

        Assert.Single(result);
    }

    private static ScheduleSlot OpenSlot(string title, string discipline)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Tenant, title, new TimeRange(Now, Later), 10, discipline: discipline, hallId: Space);
        slot.OpenBooking();
        return slot;
    }

    // #12660 — the class's own first-class offer reaches the listing's DTO, so a listing shows the figure the booking charges.
    [Fact]
    public async Task ProjectsTheSlotsOwnFirstClassOffer_AndNoneWhenItOffersNothing()
    {
        var percent = ScheduleSlot.CreateHistoricalFixture(Tenant, "Хатха", new TimeRange(Now, Later), 10, "Hatha", Space, priceKopecks: 35_000);
        percent.SetPaymentTerms(PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.OfPercent(40)), hasBookings: false);
        percent.OpenBooking();
        var free = ScheduleSlot.CreateHistoricalFixture(Tenant, "Нідра", new TimeRange(Now, Later), 10, "Hatha", Space, priceKopecks: 35_000);
        free.SetPaymentTerms(PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.Free), hasBookings: false);
        free.OpenBooking();
        var none = ScheduleSlot.CreateHistoricalFixture(Tenant, "Open Mat", new TimeRange(Now, Later), 10, "Hatha", Space, priceKopecks: 35_000);
        none.OpenBooking();

        var result = await Handle(instructors: [], slots: [percent, free, none]);

        var p = result.Single(d => d.SlotId == percent.Id.Value);
        Assert.Equal(("Percent", (byte)40), (p.TrialOfferKind, p.TrialOfferPercent));
        Assert.Equal("Free", result.Single(d => d.SlotId == free.Id.Value).TrialOfferKind);
        Assert.Equal("None", result.Single(d => d.SlotId == none.Id.Value).TrialOfferKind);
    }

    private static async Task<IReadOnlyList<PublicSlotDto>> Handle(
        IReadOnlyList<StudioInstructor> instructors,
        IReadOnlyList<ScheduleSlot> slots,
        IReadOnlyList<string>? disciplines = null)
    {
        var instructorRepo = new FakeStudioInstructorRepository();
        foreach (var i in instructors)
            await instructorRepo.AddAsync(i, CancellationToken.None);

        var slotRepo = new FakeScheduleSlotRepository();
        foreach (var s in slots)
            await slotRepo.AddAsync(s, CancellationToken.None);

        var handler = new GetPublicOpenSlotsHandler(slotRepo, instructorRepo, new AllVisibleHiddenActors());
        return await handler.HandleAsync(
            new GetPublicOpenSlotsQuery(Now.AddMinutes(-5), Later.AddHours(1), disciplines),
            CancellationToken.None);
    }
}
