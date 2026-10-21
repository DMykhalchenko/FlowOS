// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// D21-O3 — the teacher's draft of a request to a foreign studio. It is the ordinary slot draft, the teacher's alone: no tenant for any studio to read it
// by, an owner that is the teacher, an organiser that names the studio asked, and no way to open it for booking.
public sealed class ScheduleSlotHostingRequestDraftTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly TenantId Studio = TenantId.New();

    [Fact]
    public void ARequestDraft_BelongsToTheTeacherAlone_AndNamesTheStudioAsItsOrganiser()
    {
        var draft = ScheduleSlot.CreateHostingRequestDraft(Teacher, Studio, "Гостьове заняття");

        Assert.True(draft.IsHostingRequestDraft);
        Assert.Null(draft.TenantId);
        Assert.Equal(SlotOwner.Practitioner(Teacher), draft.Owner);
        Assert.Equal(SlotOrganizer.HostStudio(Studio), draft.Organizer);
        Assert.Equal(ScheduleSlotStatus.Draft, draft.Status);
        Assert.Null(draft.HallId);
        Assert.Null(draft.InstructorId);
    }

    // The studio is told of a request when it is SENT; a draft that raised an event would reach the calendar, the outbox consumers and the studio before then.
    [Fact]
    public void ARequestDraft_RaisesNoEvent()
    {
        var draft = ScheduleSlot.CreateHostingRequestDraft(Teacher, Studio, "Гостьове заняття");

        Assert.Empty(draft.DomainEvents);
    }

    [Fact]
    public void ARequestDraft_CanNeverBeOpenedForBooking()
    {
        var start = DateTimeOffset.UtcNow.AddDays(2);
        var draft = ScheduleSlot.CreateHostingRequestDraft(
            Teacher, Studio, "Гостьове заняття", new TimeRange(start, start.AddHours(1)), 10, "Hatha");

        var ex = Assert.Throws<InvalidOperationException>(() => draft.OpenBooking());

        Assert.Equal("schedule.hosting_request_required", ex.Message);
    }

    [Fact]
    public void ARequestDraft_KeepsTheFieldsItWasGiven()
    {
        var start = DateTimeOffset.UtcNow.AddDays(2);
        var terms = new PaymentTerms(PaymentTiming.Prepay, TrialOfferKind.Free, 0);

        var draft = ScheduleSlot.CreateHostingRequestDraft(
            Teacher, Studio, " Гостьове заняття ", new TimeRange(start, start.AddHours(1)), 12, "Hatha", 35000, "Опис",
            ClassFormat.Online, "https://meet.example.com/room", terms);

        Assert.Equal("Гостьове заняття", draft.Title);
        Assert.Equal(12, draft.Capacity);
        Assert.Equal(35000, draft.PriceKopecks);
        Assert.Equal(ClassFormat.Online, draft.Format);
        Assert.Equal(terms, draft.PaymentTerms);
    }

    [Fact]
    public void ARequestDraft_NeedsATitle_AndARealTeacherAndStudio()
    {
        Assert.Equal("schedule.slot_title_required",
            Assert.Throws<InvalidOperationException>(() => ScheduleSlot.CreateHostingRequestDraft(Teacher, Studio, " ")).Message);
        Assert.Equal("slot_hosting.requester_required",
            Assert.Throws<InvalidOperationException>(() => ScheduleSlot.CreateHostingRequestDraft(new PlatformActorId(Guid.Empty), Studio, "X")).Message);
        Assert.Equal("schedule.slot_organiser_required",
            Assert.Throws<InvalidOperationException>(() => ScheduleSlot.CreateHostingRequestDraft(Teacher, new TenantId(Guid.Empty), "X")).Message);
    }

    // The marker must not leak onto the other kinds of slot: an ordinary personal draft, a studio's own draft, and the class a studio confirms all have an
    // organiser that agrees with the owner.
    [Fact]
    public void OtherSlots_AreNotRequestDrafts()
    {
        var personal = ScheduleSlot.CreateDraft(null, "Особисто", SlotOwner.Practitioner(Teacher));
        var own = ScheduleSlot.CreateDraft(Studio, "Своє", organisedBy: SlotOrganizer.OwnSpace(Studio));
        var start = DateTimeOffset.UtcNow.AddDays(2);
        var hosted = ScheduleSlot.CreateHostedClass(
            Studio, Teacher, "Гостьове", new TimeRange(start, start.AddHours(1)), 10, "Hatha", null, null, null, null, null,
            ScheduleEventType.Class, null, false, ClassFormat.InPerson, null, PaymentTerms.Default, DateTimeOffset.UtcNow);

        Assert.False(personal.IsHostingRequestDraft);
        Assert.False(own.IsHostingRequestDraft);
        Assert.False(hosted.IsHostingRequestDraft);
    }
}
