using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7860 — the checks CreateScheduleSlotHandler makes before it creates a slot (the Pro gate on an online class, the
// discipline taxonomy, the hall / instructor overlap) live in that handler, not in the aggregate, so a slot born as a
// draft (#7306) skipped them. They run when the draft is OPENED, with the keys create uses. Each refusal leaves the
// slot a draft, and each is paired with a case that opens, so a handler that refused everything would not pass.
public sealed class OpenDraftSlotHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(2);

    private static async Task<(FakeScheduleSlotRepository Repo, FakeHallRepository Halls, Hall Hall)> WorldAsync()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Велика зала", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        return (repo, halls, hall);
    }

    private static ScheduleSlot Draft(
        HallId? hall, string discipline = "Hatha", DateTimeOffset? start = null, StudioInstructorId? instructor = null,
        ClassFormat format = ClassFormat.InPerson, string? link = null)
    {
        var from = start ?? Start;
        return ScheduleSlot.CreateDraft(
            Tenant, "Ранкова практика", timeRange: new TimeRange(from, from.AddHours(1)), capacity: 10,
            discipline: discipline, hallId: hall, instructorId: instructor, format: format, meetingLink: link);
    }

    private static OpenSlotForBookingHandler Handler(
        FakeScheduleSlotRepository repo, FakeHallRepository? halls, bool known = true, bool pro = false) =>
        new(repo, halls, known ? new FakeDisciplineTaxonomyReader() : new RejectingDisciplineTaxonomyReader(),
            new FakeProEntitlementQuery(studioIsPro: pro));

    private static Task<FlowOS.Modules.Scheduling.Application.Queries.ScheduleSlotDto> OpenAsync(
        OpenSlotForBookingHandler handler, ScheduleSlot slot) =>
        handler.HandleAsync(new OpenSlotForBookingCommand(Tenant, slot.Id), CancellationToken.None);

    [Fact]
    public async Task ADraftWithAKnownDisciplineAndAFreeHall_Opens()
    {
        var (repo, halls, hall) = await WorldAsync();
        var slot = Draft(hall.Id);
        await repo.AddAsync(slot, CancellationToken.None);

        var dto = await OpenAsync(Handler(repo, halls), slot);

        Assert.Equal("BookingOpen", dto.Status);
    }

    [Fact]
    public async Task ADraftWithAnUnknownDiscipline_IsRefused_AndStaysADraft()
    {
        var (repo, halls, hall) = await WorldAsync();
        var slot = Draft(hall.Id, discipline: "NotInTheTaxonomy");
        await repo.AddAsync(slot, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(Handler(repo, halls, known: false), slot));

        Assert.Equal("schedule.discipline_unknown", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, slot.Status);
        Assert.True(slot.CreationPending);
    }

    [Fact]
    public async Task ADraftOverlappingAnOpenClassInTheSameHall_IsRefused_AndStaysADraft()
    {
        var (repo, halls, hall) = await WorldAsync();
        var existing = ScheduleSlot.Create(Tenant, "Вже є", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", hall.Id);
        existing.OpenBooking();
        await repo.AddAsync(existing, CancellationToken.None);
        var slot = Draft(hall.Id, start: Start.AddMinutes(30));
        await repo.AddAsync(slot, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(Handler(repo, halls), slot));

        Assert.Equal("schedule.hall_unavailable", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, slot.Status);
    }

    // ADR-0029 / #8799 — a class and a hall rental of one window are two tables of two modules; the rental side confirms under the hall's
    // advisory lock, so the class side takes the same one BEFORE it reads the overlaps. The order is the claim: a lock taken after the
    // read would let two decisions both read «free».
    [Fact]
    public async Task OpeningADraft_TakesTheHallWindowLock_BeforeItReadsTheOverlaps()
    {
        var (repo, halls, hall) = await WorldAsync();
        var slot = Draft(hall.Id);
        await repo.AddAsync(slot, CancellationToken.None);

        await OpenAsync(Handler(repo, halls), slot);

        Assert.Equal([(Tenant, hall.Id)], repo.HallWindowLocks);
        Assert.Equal(0, repo.OverlapReadsBeforeTheFirstLock);
    }

    [Fact]
    public async Task AnOnlineClassWithNoHall_TakesNoHallWindowLock()
    {
        var (repo, halls, _) = await WorldAsync();
        var slot = Draft(hall: null, instructor: StudioInstructorId.New(), format: ClassFormat.Online, link: "https://meet.example/room");
        await repo.AddAsync(slot, CancellationToken.None);

        await OpenAsync(Handler(repo, halls, pro: true), slot);

        Assert.Empty(repo.HallWindowLocks);
    }

    // The control for the overlap test: the draft is in the same repository and at its own time, and does not
    // refuse itself.
    [Fact]
    public async Task ADraftDoesNotConflictWithItself()
    {
        var (repo, halls, hall) = await WorldAsync();
        var slot = Draft(hall.Id);
        await repo.AddAsync(slot, CancellationToken.None);

        var dto = await OpenAsync(Handler(repo, halls), slot);

        Assert.Equal("BookingOpen", dto.Status);
        Assert.Equal(0, repo.HallWindowLockReleases); // a success keeps the lock for the save that follows
    }

    [Fact]
    public async Task ADraftBookingTheSameInstructorAtTheSameTime_IsRefused()
    {
        var (repo, halls, hall) = await WorldAsync();
        var otherHall = Hall.Create(Tenant, "Мала зала", 10);
        await halls.AddAsync(otherHall, CancellationToken.None);
        var instructor = StudioInstructorId.New();
        var existing = ScheduleSlot.Create(
            Tenant, "Вже є", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", otherHall.Id, instructor);
        existing.OpenBooking();
        await repo.AddAsync(existing, CancellationToken.None);
        var slot = Draft(hall.Id, instructor: instructor);
        await repo.AddAsync(slot, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(Handler(repo, halls), slot));

        Assert.Equal("schedule.instructor_unavailable", ex.Message);
        // flowos-ops#2731 — the refusal never saves, so the transaction the hall lock opened has to be handed back by the guard.
        Assert.Single(repo.HallWindowLocks);
        Assert.Equal(1, repo.HallWindowLockReleases);
    }

    // The online quota is asked FIRST, of the studio that owns the class — before the discipline.
    [Fact]
    public async Task AnOnlineDraftOfAStudioOverItsQuota_IsRefused_BeforeAnythingElse()
    {
        var (repo, halls, _) = await WorldAsync();
        var slot = Draft(null, discipline: "NotInTheTaxonomy", format: ClassFormat.Online, link: "https://meet.example.test/r");
        await repo.AddAsync(slot, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            OpenAsync(Handler(repo, halls, known: false, pro: false), slot));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, slot.Status);
    }

    [Fact]
    public async Task AnOnlineDraftOfAProStudio_Opens()
    {
        var (repo, halls, _) = await WorldAsync();
        var slot = Draft(null, format: ClassFormat.Online, link: "https://meet.example.test/r");
        await repo.AddAsync(slot, CancellationToken.None);

        var dto = await OpenAsync(Handler(repo, halls, pro: true), slot);

        Assert.Equal("BookingOpen", dto.Status);
    }

    // An online class has no hall: with no instructor named there is nothing for it to double-book.
    [Fact]
    public async Task AnOnlineDraftWithNoInstructor_IsNotComparedWithOtherClasses()
    {
        var (repo, halls, hall) = await WorldAsync();
        var existing = ScheduleSlot.Create(Tenant, "Вже є", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", hall.Id);
        existing.OpenBooking();
        await repo.AddAsync(existing, CancellationToken.None);
        var slot = Draft(null, format: ClassFormat.Online, link: "https://meet.example.test/r");
        await repo.AddAsync(slot, CancellationToken.None);

        var dto = await OpenAsync(Handler(repo, halls, pro: true), slot);

        Assert.Equal("BookingOpen", dto.Status);
    }

    [Fact]
    public async Task AnOnlineDraftWithoutALink_CannotBeOpened()
    {
        var (repo, halls, _) = await WorldAsync();
        var slot = Draft(null, format: ClassFormat.Online);
        await repo.AddAsync(slot, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(Handler(repo, halls, pro: true), slot));

        Assert.Equal("schedule.online_link_required", ex.Message);
    }

    // Fail closed: a handler built without the taxonomy cannot open a DRAFT, though it still opens a slot that was
    // created whole (the seed scenarios construct it that way and never pass through a draft).
    [Fact]
    public async Task AHandlerWithoutTheTaxonomy_FailsClosedForADraft_ButOpensASlotCreatedWhole()
    {
        var (repo, halls, hall) = await WorldAsync();
        var draft = Draft(hall.Id);
        var whole = ScheduleSlot.Create(Tenant, "Одразу", new TimeRange(Start.AddDays(1), Start.AddDays(1).AddHours(1)), 10, "Hatha", hall.Id);
        await repo.AddAsync(draft, CancellationToken.None);
        await repo.AddAsync(whole, CancellationToken.None);
        var bare = new OpenSlotForBookingHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(bare, draft));
        var opened = await OpenAsync(bare, whole);

        Assert.Equal("schedule.discipline_unknown", ex.Message);
        Assert.Equal("BookingOpen", opened.Status);
    }

    // QA, review of #7863 — Create resolves the studio's own space for an in-person class named without one and compares
    // against THAT hall. A draft saved without a hall gets the same space at open, and does not open hall-less.
    [Fact]
    public async Task AnInPersonDraftWithNoHall_IsGivenTheStudiosSpace_AndOpens()
    {
        var (repo, halls, hall) = await WorldAsync();
        var slot = Draft(null);
        await repo.AddAsync(slot, CancellationToken.None);

        var dto = await OpenAsync(Handler(repo, halls), slot);

        Assert.Equal("BookingOpen", dto.Status);
        Assert.Equal(hall.Id, slot.HallId);
    }

    [Fact]
    public async Task AnInPersonDraftWithNoHall_OverlappingAnOpenClassInTheStudiosOnlyHall_IsRefused()
    {
        var (repo, halls, hall) = await WorldAsync();
        var existing = ScheduleSlot.Create(Tenant, "Вже є", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", hall.Id);
        existing.OpenBooking();
        await repo.AddAsync(existing, CancellationToken.None);
        var slot = Draft(null, start: Start.AddMinutes(30));
        await repo.AddAsync(slot, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(Handler(repo, halls), slot));

        Assert.Equal("schedule.hall_unavailable", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, slot.Status);
    }

    [Fact]
    public async Task AnInPersonDraftWithNoHall_OverTheStudiosSpaceCapacity_IsRefused()
    {
        var (repo, halls, _) = await WorldAsync();
        var slot = ScheduleSlot.CreateDraft(
            Tenant, "P", timeRange: new TimeRange(Start, Start.AddHours(1)), capacity: 30, discipline: "Hatha");
        await repo.AddAsync(slot, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(Handler(repo, halls), slot));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    [Fact]
    public async Task AnInPersonDraftOfAStudioWithNoSpace_IsRefused()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = Draft(null);
        await repo.AddAsync(slot, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            OpenAsync(Handler(repo, new FakeHallRepository()), slot));

        Assert.Equal("schedule.studio_has_no_space", ex.Message);
    }
}
