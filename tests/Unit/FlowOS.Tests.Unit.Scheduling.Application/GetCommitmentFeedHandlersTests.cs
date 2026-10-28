using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #2100 — teacher/host «Актуальне» commitments: OWN led classes / studio events over a ±window,
// past + future, ALL non-cancelled (not just forward booking-open, unlike the «Розклад»/«Студія» lenses).
public sealed class GetCommitmentFeedHandlersTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 7, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset From = Now.AddDays(-7);
    private static readonly DateTimeOffset To = Now.AddDays(7);
    private static readonly HallId Space = HallId.New();

    private static ScheduleSlot Slot(string title, DateTimeOffset start, StudioInstructorId instructorId)
        => ScheduleSlot.CreateHistoricalFixture(Studio, title, new TimeRange(start, start.AddHours(1)), 10, "Hatha", Space, instructorId);

    [Fact]
    public async Task TeacherCommitments_IncludeNonCancelledPastAndFuture_ExcludeCancelled()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Olena");
        instructor.LinkActor(teacher);

        var pastAttended = Slot("Past Flow", Now.AddDays(-2), instructor.Id); // past, BookingOpen
        pastAttended.OpenBooking();
        var futureDraft = Slot("Future Draft", Now.AddDays(3), instructor.Id); // future, Draft (never opened) — still a commitment
        var cancelled = Slot("Cancelled", Now.AddDays(1), instructor.Id);
        cancelled.Cancel("studio.closed", Now);
        var outOfWindow = Slot("Later", Now.AddDays(30), instructor.Id);
        outOfWindow.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        foreach (var s in new[] { pastAttended, futureDraft, cancelled, outOfWindow })
            await slots.AddAsync(s, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetTeacherCommitmentsHandler(instructors, slots);
        var result = await handler.HandleAsync(new GetTeacherCommitmentsQuery(teacher, From, To), CancellationToken.None);

        var titles = result.Select(r => r.Title).ToList();
        Assert.Equal(["Past Flow", "Future Draft"], titles); // ordered by start; past + non-open future kept
        Assert.DoesNotContain("Cancelled", titles);
        Assert.DoesNotContain("Later", titles);
        Assert.Equal("Olena", result[0].InstructorDisplayName);
    }

    [Fact]
    public async Task TeacherCommitments_NoLinkedInstructor_Empty()
    {
        var handler = new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository(), new FakeScheduleSlotRepository());
        var result = await handler.HandleAsync(
            new GetTeacherCommitmentsQuery(new PlatformActorId(Guid.NewGuid()), From, To), CancellationToken.None);
        Assert.Empty(result);
    }

    // #6520 — a practitioner with ZERO StudioInstructor links anywhere (DEC-107's venue-less target
    // audience) still owns their own slot directly (SlotOwner.Practitioner), and that must surface here:
    // before #6520 `instructors.Count == 0` short-circuited to an empty list regardless of ownership.
    [Fact]
    public async Task TeacherCommitments_OwnedVenuelessSlot_NoLinkedInstructor_StillAppears()
    {
        var practitioner = new PlatformActorId(Guid.NewGuid());
        var owned = ScheduleSlot.CreateHistoricalFixture(null, "Venue-less Flow", new TimeRange(Now.AddDays(1), Now.AddDays(1).AddHours(1)),
            10, "Hatha", null, ownedBy: SlotOwner.Practitioner(practitioner));

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(owned, CancellationToken.None);

        var handler = new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository(), slots);
        var result = await handler.HandleAsync(new GetTeacherCommitmentsQuery(practitioner, From, To), CancellationToken.None);

        Assert.Equal("Venue-less Flow", Assert.Single(result).Title);
    }

    // #8538 — a draft of a REQUEST to a foreign studio (DEC-373) is not a commitment: «Календар» draws it from the author's request list (#8266), and a
    // second row here showed it twice. The ordinary draft beside it is the positive half — it IS still a commitment, so the filter drops the request and nothing else.
    [Fact]
    public async Task TeacherCommitments_ARequestDraft_IsNotACommitment_AnOrdinaryDraftStaysOne()
    {
        var practitioner = new PlatformActorId(Guid.NewGuid());
        var range = new TimeRange(Now.AddDays(2), Now.AddDays(2).AddHours(1));
        var ordinaryDraft = ScheduleSlot.CreateHistoricalFixture(null, "My own draft", range, 10, "Hatha", null, ownedBy: SlotOwner.Practitioner(practitioner));
        var requestDraft = ScheduleSlot.CreateHostingRequestDraft(practitioner, Studio, "Request to a studio", range);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(ordinaryDraft, CancellationToken.None);
        await slots.AddAsync(requestDraft, CancellationToken.None);

        var handler = new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository(), slots);
        var result = await handler.HandleAsync(new GetTeacherCommitmentsQuery(practitioner, From, To), CancellationToken.None);

        Assert.Equal("My own draft", Assert.Single(result).Title);
    }

    // A cancelled owned slot is not a live commitment, matching the instructor-led case above.
    [Fact]
    public async Task TeacherCommitments_CancelledOwnedSlot_Excluded()
    {
        var practitioner = new PlatformActorId(Guid.NewGuid());
        var owned = ScheduleSlot.CreateHistoricalFixture(null, "Cancelled Venue-less", new TimeRange(Now.AddDays(1), Now.AddDays(1).AddHours(1)),
            10, "Hatha", null, ownedBy: SlotOwner.Practitioner(practitioner));
        owned.Cancel("practitioner.cancelled", Now);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(owned, CancellationToken.None);

        var handler = new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository(), slots);
        var result = await handler.HandleAsync(new GetTeacherCommitmentsQuery(practitioner, From, To), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task HostCommitments_IncludeNonCancelledPastAndFuture_ExcludeCancelled()
    {
        var instructor = StudioInstructor.Create(Studio, "Ihor");
        var pastHeld = Slot("Past Studio Event", Now.AddDays(-1), instructor.Id);
        pastHeld.OpenBooking();
        var futureDraft = Slot("Future Studio Draft", Now.AddDays(2), instructor.Id);
        var cancelled = Slot("Cancelled Studio", Now.AddDays(1), instructor.Id);
        cancelled.Cancel("studio.closed", Now);

        var slots = new FakeScheduleSlotRepository();
        foreach (var s in new[] { pastHeld, futureDraft, cancelled })
            await slots.AddAsync(s, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetHostCommitmentsHandler(slots, instructors);
        var result = await handler.HandleAsync(new GetHostCommitmentsQuery(Studio, From, To), CancellationToken.None);

        var titles = result.Select(r => r.Title).ToList();
        Assert.Equal(["Past Studio Event", "Future Studio Draft"], titles);
        Assert.DoesNotContain("Cancelled Studio", titles);
    }
}
