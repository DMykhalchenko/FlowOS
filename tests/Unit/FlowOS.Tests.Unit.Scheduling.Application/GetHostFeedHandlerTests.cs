using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class GetHostFeedHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly TenantId OtherStudio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2025, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private static readonly DateTimeOffset WindowEnd = Now.AddDays(30);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task GetFeed_ReturnsStudioOpenSlotsWithInstructorName()
    {
        var instructor = StudioInstructor.Create(Studio, "Maria");
        var open = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening Yin", new TimeRange(Now, Later), 12, "Yin", Space, instructor.Id);
        open.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(open, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetHostFeedHandler(slots, instructors);
        var result = await handler.HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(open.Id.Value, result[0].Id);
        Assert.Equal("Maria", result[0].InstructorDisplayName);
        Assert.Equal(12, result[0].CapacityTotal);
    }

    // #8134 — the one-line class row says «Перенесено на …» and «Пауза · продовжимо о …» from the SLOT; the host feed built its DTO without either, so the primary surface
    // never showed them (only the teacher's feed did). A moved open class carries the start its attendees were first told; a paused one, when it goes on; every row, its status.
    [Fact]
    public async Task GetFeed_AMovedClass_CarriesItsOriginalStart_AndAPausedOne_WhenItGoesOn()
    {
        var instructor = StudioInstructor.Create(Studio, "Maria");
        var moved = ScheduleSlot.CreateHistoricalFixture(Studio, "Moved", new TimeRange(Now.AddHours(5), Now.AddHours(6)), 12, "Yin", Space, instructor.Id);
        moved.OpenBooking();
        moved.UpdateTimeRange(new TimeRange(Now.AddHours(7), Now.AddHours(8)), Now);
        var paused = ScheduleSlot.CreateHistoricalFixture(Studio, "Paused", new TimeRange(Now.AddMinutes(-10), Now.AddHours(1)), 12, "Yin", Space, instructor.Id);
        paused.OpenBooking();
        var resume = Now.AddMinutes(40);
        paused.Pause(resume, Now);
        var plain = ScheduleSlot.CreateHistoricalFixture(Studio, "Plain", new TimeRange(Now.AddHours(2), Now.AddHours(3)), 12, "Yin", Space, instructor.Id);
        plain.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        foreach (var slot in new[] { moved, paused, plain })
            await slots.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var result = await new GetHostFeedHandler(slots, instructors).HandleAsync(new GetHostFeedQuery(Studio, Now.AddHours(-1), WindowEnd, IncludePaused: true), CancellationToken.None);

        var movedRow = Assert.Single(result, r => r.Title == "Moved");
        Assert.Equal(Now.AddHours(5), movedRow.OriginalStart);
        Assert.Equal("BookingOpen", movedRow.Status);
        var pausedRow = Assert.Single(result, r => r.Title == "Paused");
        Assert.Equal(resume, pausedRow.ResumeAtUtc);
        Assert.Equal("Paused", pausedRow.Status);
        var plainRow = Assert.Single(result, r => r.Title == "Plain");
        Assert.Null(plainRow.OriginalStart);
        Assert.Null(plainRow.ResumeAtUtc);
    }

    // The negative half, and the one that can say NO: without IncludePaused (every consumer but the class row, which the Web host turns on only behind its flag) the feed lists
    // exactly what it listed before — a paused class is not in it, a moved one still carries its original start.
    [Fact]
    public async Task GetFeed_WithoutIncludePaused_ListsNoPausedClass_AsItAlwaysDid()
    {
        var instructor = StudioInstructor.Create(Studio, "Maria");
        var paused = ScheduleSlot.CreateHistoricalFixture(Studio, "Paused", new TimeRange(Now.AddMinutes(-10), Now.AddHours(1)), 12, "Yin", Space, instructor.Id);
        paused.OpenBooking();
        paused.Pause(Now.AddMinutes(40), Now);
        var open = ScheduleSlot.CreateHistoricalFixture(Studio, "Open", new TimeRange(Now.AddHours(2), Now.AddHours(3)), 12, "Yin", Space, instructor.Id);
        open.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(paused, CancellationToken.None);
        await slots.AddAsync(open, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var result = await new GetHostFeedHandler(slots, instructors).HandleAsync(new GetHostFeedQuery(Studio, Now.AddHours(-1), WindowEnd), CancellationToken.None);

        Assert.Equal("Open", Assert.Single(result).Title);
    }

    // #5565 — the negative half of the face contract, and the one that can say NO: a studio's roster can
    // hold an instructor who is not a platform actor at all (a name on a schedule, never signed in). Their
    // row must carry NO actor, so the Web layer resolves no face rather than the wrong person's.
    [Fact]
    public async Task GetFeed_AnInstructorWithNoLinkedActor_CarriesNoActor()
    {
        var instructor = StudioInstructor.Create(Studio, "Maria");
        var open = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening Yin", new TimeRange(Now, Later), 12, "Yin", Space, instructor.Id);
        open.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(open, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetHostFeedHandler(slots, instructors);
        var result = await handler.HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Null(Assert.Single(result).InstructorActorId);
    }

    [Fact]
    public async Task GetFeed_AnInstructorWhoIsAnActor_CarriesThatActor()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Maria");
        instructor.LinkActor(teacher);
        var open = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening Yin", new TimeRange(Now, Later), 12, "Yin", Space, instructor.Id);
        open.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(open, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetHostFeedHandler(slots, instructors);
        var result = await handler.HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Equal(teacher.Value, Assert.Single(result).InstructorActorId);
    }

    [Fact]
    public async Task GetFeed_ExcludesOtherTenantsSlots()
    {
        var foreign = ScheduleSlot.CreateHistoricalFixture(OtherStudio, "Foreign", new TimeRange(Now, Later), 8, "Hatha", Space);
        foreign.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(foreign, CancellationToken.None);

        var handler = new GetHostFeedHandler(slots, new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetFeed_NoSlots_ReturnsEmpty()
    {
        var handler = new GetHostFeedHandler(new FakeScheduleSlotRepository(), new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }

    // DEC-255 D21-S1 (#7432, board ActualSubst): the host's row says «шукаємо заміну» while the newest request is awaited, or was declined and no one has been put in since; not once someone
    // accepted, and not once the host put a leader in after the decline.
    private async Task<(IReadOnlyList<FeedSlotDto> Rows, ScheduleSlot Slot)> FeedWithRequest(Action<ScheduleSlot, SubstitutionRequest, StudioInstructor>? afterwards, bool decline)
    {
        var maria = StudioInstructor.Create(Studio, "Maria");
        var olena = StudioInstructor.Create(Studio, "Olena");
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening", new TimeRange(Now.AddDays(3), Now.AddDays(3).AddHours(1)), 12, "Yin", Space, maria.Id);
        slot.OpenBooking();
        var teacher = PlatformActorId.New();
        var request = SubstitutionRequest.Request(Studio, slot.Id, SubstitutionScope.ThisClass, null, olena.Id, teacher, PlatformActorId.New(), slot.ScheduledRange.StartUtc, null, Now);
        if (decline)
            request.Decline(teacher, Now.AddHours(1));
        afterwards?.Invoke(slot, request, olena);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(maria, CancellationToken.None);
        await instructors.AddAsync(olena, CancellationToken.None);
        var requests = new FakeSubstitutionRequestRepository();
        await requests.AddAsync(request, CancellationToken.None);

        var rows = await new GetHostFeedHandler(slots, instructors, requests).HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);
        return (rows, slot);
    }

    [Fact]
    public async Task GetFeed_ARequestAwaited_MarksTheClassAsSeekingAReplacement()
    {
        var (rows, _) = await FeedWithRequest(null, decline: false);

        Assert.True(Assert.Single(rows).SeekingReplacement);
    }

    [Fact]
    public async Task GetFeed_ADeclinedRequest_StillSeeks_UntilALeaderIsPutIn()
    {
        var (declined, _) = await FeedWithRequest(null, decline: true);
        Assert.True(Assert.Single(declined).SeekingReplacement);

        var (replaced, slot) = await FeedWithRequest((s, _, olena) => s.ReplaceLeader(olena.Id, Now.AddHours(2)), decline: true);
        var row = Assert.Single(replaced);
        Assert.False(row.SeekingReplacement);
        Assert.True(row.LeaderReplaced);
        Assert.True(slot.LeaderReplaced);
    }

    [Fact]
    public async Task GetFeed_AnAcceptedRequest_DoesNotSeek()
    {
        var (rows, _) = await FeedWithRequest((s, r, olena) => { r.Accept(r.RequestedActorId, Now.AddHours(1)); s.ReplaceLeader(olena.Id, Now.AddHours(1)); }, decline: false);

        Assert.False(Assert.Single(rows).SeekingReplacement);
    }

    // The host's «Актуальне» rows are the commitments feed, not this one: it says the same, off the same reading.
    [Fact]
    public async Task Commitments_ARequestAwaited_MarksTheClassAsSeekingAReplacement()
    {
        var maria = StudioInstructor.Create(Studio, "Maria");
        var olena = StudioInstructor.Create(Studio, "Olena");
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening", new TimeRange(Now.AddDays(3), Now.AddDays(3).AddHours(1)), 12, "Yin", Space, maria.Id);
        slot.OpenBooking();
        var teacher = PlatformActorId.New();
        var request = SubstitutionRequest.Request(Studio, slot.Id, SubstitutionScope.ThisClass, null, olena.Id, teacher, PlatformActorId.New(), slot.ScheduledRange.StartUtc, null, Now);
        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(maria, CancellationToken.None);
        var requests = new FakeSubstitutionRequestRepository();
        await requests.AddAsync(request, CancellationToken.None);

        var rows = await new GetHostCommitmentsHandler(slots, instructors, requests).HandleAsync(new GetHostCommitmentsQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.True(Assert.Single(rows).SeekingReplacement);
    }
}
