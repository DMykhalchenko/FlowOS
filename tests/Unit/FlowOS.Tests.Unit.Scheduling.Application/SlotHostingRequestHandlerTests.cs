using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7422 — the hosting-request orchestration: a teacher sends a studio a request, and only the studio's
// confirmation mints the published slot (DoD#1). The domain transitions themselves are covered by
// SlotHostingRequestTests; these exercise the handlers that drive them.
public sealed class SlotHostingRequestHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.AddMinutes(5);
    private static readonly DateTimeOffset Start = Now.AddDays(1);
    private static readonly DateTimeOffset End = Start.AddHours(1);

    private static async Task<FakeHallRepository> SeededHallsAsync()
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Studio, "Default Space", 20), CancellationToken.None);
        return halls;
    }

    private static SendSlotHostingRequestCommand Ask(ClassFormat format = ClassFormat.InPerson, string? meetingLink = null)
        => new(Studio, Teacher, "Visiting Flow", Start, End, 10, "Hatha", Format: format, MeetingLink: meetingLink);

    [Fact]
    public async Task Send_FilesAPendingRequest_AndMintsNoSlot()
    {
        var requests = new FakeSlotHostingRequestRepository();
        var slots = new FakeScheduleSlotRepository();
        var handler = new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now));

        var request = await handler.HandleAsync(Ask(), CancellationToken.None);

        Assert.Equal(SlotHostingStatus.Pending, request.Status);
        Assert.Single(requests.Store);
        // DoD#1 — nothing enters the studio's schedule until the studio confirms.
        Assert.Equal(0, await slots.CountByTenantAsync(Studio, CancellationToken.None));
    }

    [Fact]
    public async Task Send_Twice_ForTheSameProposedSlot_ReturnsTheSameRequest()
    {
        var requests = new FakeSlotHostingRequestRepository();
        var handler = new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now));

        var first = await handler.HandleAsync(Ask(), CancellationToken.None);
        var second = await handler.HandleAsync(Ask(), CancellationToken.None);

        Assert.Equal(first.Id, second.Id);
        Assert.Single(requests.Store);
    }

    [Fact]
    public async Task Confirm_MintsAnOpenSlotOwnedByTheStudio_RecordingTheTeacher_AndConfirmsTheRequest()
    {
        var requests = new FakeSlotHostingRequestRepository();
        var slots = new FakeScheduleSlotRepository();
        var send = new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now));
        var request = await send.HandleAsync(Ask(), CancellationToken.None);

        var confirm = new ConfirmSlotHostingRequestHandler(requests, slots, await SeededHallsAsync(), new FixedTimeProvider(Now));
        await confirm.HandleAsync(new ConfirmSlotHostingRequestCommand(Studio, request.Id), CancellationToken.None);

        var slot = Assert.Single(await slots.GetByTenantAsync(Studio, 0, 10, CancellationToken.None));
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        Assert.Equal(SlotOwner.Studio(Studio), slot.Owner);
        Assert.Equal(SlotOrganizerKind.HostStudio, slot.Organizer.Kind);
        Assert.Equal(Teacher, slot.OrganisingTeacherActorId);

        Assert.Equal(SlotHostingStatus.Confirmed, request.Status);
        Assert.Equal(slot.Id, request.PublishedSlotId);
    }

    // Review of #8243: the hall is fixed at confirm, so the rule every path that fixes (hall, time) obeys runs here — a hall already holding a live class in the window refuses (schedule.hall_unavailable),
    // the request stays Pending and nothing is minted; the sheet's «вільний» is advisory and can be older than the click.
    [Fact]
    public async Task Confirm_IntoAHallThatHoldsAClassInTheWindow_IsRefused_AndNothingChanges()
    {
        var requests = new FakeSlotHostingRequestRepository();
        var slots = new FakeScheduleSlotRepository();
        var halls = await SeededHallsAsync();
        var hall = (await halls.GetByTenantAsync(Studio, CancellationToken.None))[0];
        await slots.AddAsync(ScheduleSlot.Create(Studio, "Заняття студії", new(Start.AddMinutes(10), End.AddMinutes(-10)), 5, discipline: "Yin", hallId: hall.Id), CancellationToken.None);
        var request = await new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now)).HandleAsync(Ask(), CancellationToken.None);

        var confirm = new ConfirmSlotHostingRequestHandler(requests, slots, halls, new FixedTimeProvider(Now));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => confirm.HandleAsync(new ConfirmSlotHostingRequestCommand(Studio, request.Id, hall.Id), CancellationToken.None));

        Assert.Equal("schedule.hall_unavailable", ex.Message);
        Assert.Equal(SlotHostingStatus.Pending, request.Status);
        Assert.Equal(1, await slots.CountByTenantAsync(Studio, CancellationToken.None));       // only the studio's own class
    }

    [Fact]
    public async Task Confirm_IntoAFreeHall_StillConfirms_WhenAnotherHallIsBusy()
    {
        var requests = new FakeSlotHostingRequestRepository();
        var slots = new FakeScheduleSlotRepository();
        var halls = await SeededHallsAsync();
        var busy = (await halls.GetByTenantAsync(Studio, CancellationToken.None))[0];
        var free = Hall.Create(Studio, "Вільний зал", 20);
        await halls.AddAsync(free, CancellationToken.None);
        await slots.AddAsync(ScheduleSlot.Create(Studio, "Заняття студії", new(Start, End), 5, discipline: "Yin", hallId: busy.Id), CancellationToken.None);
        var request = await new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now)).HandleAsync(Ask(), CancellationToken.None);

        await new ConfirmSlotHostingRequestHandler(requests, slots, halls, new FixedTimeProvider(Now))
            .HandleAsync(new ConfirmSlotHostingRequestCommand(Studio, request.Id, free.Id), CancellationToken.None);

        Assert.Equal(SlotHostingStatus.Confirmed, request.Status);
    }

    [Fact]
    public async Task Confirm_OnlineRequest_MintsAnOnlineSlotWithNoHall()
    {
        var requests = new FakeSlotHostingRequestRepository();
        var slots = new FakeScheduleSlotRepository();
        var send = new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now));
        var request = await send.HandleAsync(Ask(ClassFormat.Online, "https://meet.example/abc"), CancellationToken.None);

        // No hall is seeded: an online class must resolve none rather than fall to the default-space lookup.
        var confirm = new ConfirmSlotHostingRequestHandler(requests, slots, new FakeHallRepository(), new FixedTimeProvider(Now));
        await confirm.HandleAsync(new ConfirmSlotHostingRequestCommand(Studio, request.Id), CancellationToken.None);

        var slot = Assert.Single(await slots.GetByTenantAsync(Studio, 0, 10, CancellationToken.None));
        Assert.Equal(ClassFormat.Online, slot.Format);
        Assert.Null(slot.HallId);
    }

    [Fact]
    public async Task Decline_MovesTheRequestToDeclined()
    {
        var requests = new FakeSlotHostingRequestRepository();
        var request = await new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now)).HandleAsync(Ask(), CancellationToken.None);

        await new DeclineSlotHostingRequestHandler(requests, new FixedTimeProvider(Now))
            .HandleAsync(new DeclineSlotHostingRequestCommand(Studio, request.Id, "full"), CancellationToken.None);

        Assert.Equal(SlotHostingStatus.Declined, request.Status);
    }

    [Fact]
    public async Task Cancel_ByTeacher_WithAnotherActor_IsRefused()
    {
        var requests = new FakeSlotHostingRequestRepository();
        var request = await new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now)).HandleAsync(Ask(), CancellationToken.None);
        var cancel = new CancelSlotHostingRequestHandler(requests, new FixedTimeProvider(Now));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => cancel.HandleAsync(
            new CancelSlotHostingRequestCommand(Studio, request.Id, HostingParty.Teacher, PlatformActorId.New()), CancellationToken.None));
        Assert.Equal("slot_hosting.not_the_requester", ex.Message);
        Assert.Equal(SlotHostingStatus.Pending, request.Status);
    }

    [Fact]
    public async Task Cancel_ByStudio_MovesTheRequestToCancelled()
    {
        var requests = new FakeSlotHostingRequestRepository();
        var request = await new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now)).HandleAsync(Ask(), CancellationToken.None);

        await new CancelSlotHostingRequestHandler(requests, new FixedTimeProvider(Now))
            .HandleAsync(new CancelSlotHostingRequestCommand(Studio, request.Id, HostingParty.Studio), CancellationToken.None);

        Assert.Equal(SlotHostingStatus.Cancelled, request.Status);
    }

    [Fact]
    public async Task ExpireDue_ExpiresOnlyRequestsPastTheirDeadline()
    {
        var requests = new FakeSlotHostingRequestRepository();
        var request = await new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now)).HandleAsync(Ask(), CancellationToken.None);

        // Before the class start: nothing is due.
        var none = await new ExpireDueSlotHostingRequestsHandler(requests, new FixedTimeProvider(Now))
            .HandleAsync(new ExpireDueSlotHostingRequestsCommand(), CancellationToken.None);
        Assert.Equal(0, none);
        Assert.Equal(SlotHostingStatus.Pending, request.Status);

        // After the class start: it expires.
        var expired = await new ExpireDueSlotHostingRequestsHandler(requests, new FixedTimeProvider(Start.AddMinutes(1)))
            .HandleAsync(new ExpireDueSlotHostingRequestsCommand(), CancellationToken.None);
        Assert.Equal(1, expired);
        Assert.Equal(SlotHostingStatus.Expired, request.Status);
    }
}
