using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

public sealed class SlotHostingRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeRange FutureRange = new(Now.AddDays(2), Now.AddDays(2).AddHours(1));

    private static SlotHostingRequest APendingRequest(
        ClassFormat format = ClassFormat.InPerson,
        string? meetingLink = null,
        ScheduleEventType eventType = ScheduleEventType.Class,
        int capacity = 10,
        bool byInvitation = false) =>
        SlotHostingRequest.Request(
            TenantId.New(), PlatformActorId.New(), "Ранкова практика", FutureRange, capacity, "yoga",
            priceKopecks: 15000, description: null, coverImageUrl: null, eventType, format, meetingLink,
            byInvitation, paymentTerms: null, Now);

    [Fact]
    public void Request_Valid_IsPending_StoresSpec_DeadlineIsStart_AndEmitsSent()
    {
        var studio = TenantId.New();
        var teacher = PlatformActorId.New();

        var request = SlotHostingRequest.Request(
            studio, teacher, "  Ранкова практика  ", FutureRange, 10, " yoga ",
            priceKopecks: 15000, description: " a class ", coverImageUrl: " /media/x ",
            ScheduleEventType.Class, ClassFormat.InPerson, meetingLink: null, byInvitation: false,
            paymentTerms: null, Now);

        Assert.Equal(SlotHostingStatus.Pending, request.Status);
        Assert.Equal(studio, request.TenantId);
        Assert.Equal(teacher, request.RequesterActorId);
        Assert.Equal("Ранкова практика", request.Title);
        Assert.Equal("yoga", request.Discipline);
        Assert.Equal("a class", request.Description);
        Assert.Equal("/media/x", request.CoverImageUrl);
        Assert.Equal(FutureRange.StartUtc, request.ResponseDeadlineUtc);
        Assert.Null(request.PublishedSlotId);
        var evt = Assert.Single(request.DomainEvents.OfType<SlotHostingRequestSent>());
        Assert.Equal(request.Id, evt.RequestId);
        Assert.Equal(FutureRange.StartUtc, evt.StartUtc);
    }

    // A non-empty but malformed online link passes the online_link_required check yet could never be minted
    // (CreateHostedClass → MeetingLink.Create rejects it) — so it is refused at the door, not left Pending.
    [Fact]
    public void Request_OnlineWithMalformedLink_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => APendingRequest(ClassFormat.Online, meetingLink: "hello"));
        Assert.Equal("schedule.meeting_link_invalid", ex.Message);
    }

    // A hosting request mints ONE slot at Confirm (no RecurrenceGroupId), so a Series spec could never be
    // confirmed — refused at the door, like the malformed link above.
    [Fact]
    public void Request_Series_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => APendingRequest(eventType: ScheduleEventType.Series));
        Assert.Equal("schedule.event_type_series_requires_recurrence", ex.Message);
    }

    [Fact]
    public void Request_WithEmptyRequester_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => SlotHostingRequest.Request(
            TenantId.New(), new PlatformActorId(Guid.Empty), "T", FutureRange, 10, "yoga",
            null, null, null, ScheduleEventType.Class, ClassFormat.InPerson, null, false, null, Now));

        Assert.Equal("slot_hosting.requester_required", ex.Message);
    }

    [Fact]
    public void Request_WithStartInThePast_Throws()
    {
        var past = new TimeRange(Now.AddHours(-1), Now.AddHours(1));

        var ex = Assert.Throws<InvalidOperationException>(() => SlotHostingRequest.Request(
            TenantId.New(), PlatformActorId.New(), "T", past, 10, "yoga",
            null, null, null, ScheduleEventType.Class, ClassFormat.InPerson, null, false, null, Now));

        Assert.Equal("slot_hosting.window_in_past", ex.Message);
    }

    [Fact]
    public void Request_OnlineWithoutLink_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            APendingRequest(format: ClassFormat.Online, meetingLink: null));

        Assert.Equal("schedule.online_link_required", ex.Message);
    }

    [Fact]
    public void Request_InPersonWithLink_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            APendingRequest(format: ClassFormat.InPerson, meetingLink: "https://meet.example/x"));

        Assert.Equal("schedule.meeting_link_requires_online", ex.Message);
    }

    [Fact]
    public void Request_ByInvitationOnNonIndividual_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            APendingRequest(eventType: ScheduleEventType.Class, capacity: 10, byInvitation: true));

        Assert.Equal("schedule.by_invitation_requires_individual", ex.Message);
    }

    [Fact]
    public void Confirm_FromPending_IsConfirmed_RecordsSlot_AndEmits()
    {
        var request = APendingRequest();
        var slotId = ScheduleSlotId.New();

        request.Confirm(slotId, Now.AddDays(1));

        Assert.Equal(SlotHostingStatus.Confirmed, request.Status);
        Assert.Equal(slotId, request.PublishedSlotId);
        var evt = Assert.Single(request.DomainEvents.OfType<SlotHostingRequestConfirmed>());
        Assert.Equal(slotId, evt.PublishedSlotId);
    }

    [Fact]
    public void Confirm_AfterTheStart_Throws()
    {
        var request = APendingRequest();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            request.Confirm(ScheduleSlotId.New(), FutureRange.StartUtc.AddMinutes(1)));

        Assert.Equal("slot_hosting.window_in_past", ex.Message);
    }

    [Fact]
    public void Confirm_WhenNotPending_Throws()
    {
        var request = APendingRequest();
        request.Decline("busy", Now.AddHours(1));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            request.Confirm(ScheduleSlotId.New(), Now.AddHours(2)));

        Assert.Equal("slot_hosting.not_pending", ex.Message);
    }

    [Fact]
    public void Decline_FromPending_IsDeclined_AndEmits()
    {
        var request = APendingRequest();

        request.Decline("hall_busy", Now.AddHours(1));

        Assert.Equal(SlotHostingStatus.Declined, request.Status);
        Assert.Equal("hall_busy", request.ReasonCode);
        Assert.Single(request.DomainEvents.OfType<SlotHostingRequestDeclined>());
    }

    [Fact]
    public void Decline_WithEmptyReason_Throws()
    {
        var request = APendingRequest();

        var ex = Assert.Throws<InvalidOperationException>(() => request.Decline("  ", Now.AddHours(1)));

        Assert.Equal("slot_hosting.reason_code_required", ex.Message);
    }

    [Fact]
    public void Cancel_FromPending_ByTeacher_IsCancelled_AndEmits()
    {
        var request = APendingRequest();

        request.Cancel(HostingParty.Teacher, "changed_mind", Now.AddHours(1));

        Assert.Equal(SlotHostingStatus.Cancelled, request.Status);
        Assert.Equal(HostingParty.Teacher, request.CancelledBy);
        var evt = Assert.Single(request.DomainEvents.OfType<SlotHostingRequestCancelled>());
        Assert.Equal(HostingParty.Teacher, evt.CancelledBy);
    }

    [Fact]
    public void Cancel_AfterConfirm_Throws_BecauseItIsPendingOnly()
    {
        var request = APendingRequest();
        request.Confirm(ScheduleSlotId.New(), Now.AddDays(1));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            request.Cancel(HostingParty.Studio, "x", Now.AddDays(1)));

        Assert.Equal("slot_hosting.not_pending", ex.Message);
    }

    [Fact]
    public void Expire_WhenDue_IsExpired_ReturnsTrue_AndEmits()
    {
        var request = APendingRequest();

        var expired = request.Expire(FutureRange.StartUtc);

        Assert.True(expired);
        Assert.Equal(SlotHostingStatus.Expired, request.Status);
        Assert.Single(request.DomainEvents.OfType<SlotHostingRequestExpired>());
    }

    [Fact]
    public void Expire_BeforeTheDeadline_ReturnsFalse_AndEmitsNothing()
    {
        var request = APendingRequest();

        var expired = request.Expire(FutureRange.StartUtc.AddMinutes(-1));

        Assert.False(expired);
        Assert.Equal(SlotHostingStatus.Pending, request.Status);
        Assert.Empty(request.DomainEvents.OfType<SlotHostingRequestExpired>());
    }

    [Fact]
    public void Expire_WhenNotPending_ReturnsFalse()
    {
        var request = APendingRequest();
        request.Confirm(ScheduleSlotId.New(), Now.AddDays(1));

        var expired = request.Expire(FutureRange.StartUtc.AddHours(1));

        Assert.False(expired);
        Assert.Equal(SlotHostingStatus.Confirmed, request.Status);
    }
}
