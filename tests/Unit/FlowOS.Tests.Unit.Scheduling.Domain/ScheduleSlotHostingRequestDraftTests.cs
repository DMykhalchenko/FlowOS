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

    private static ScheduleSlot DraftWithTime(ClassFormat format = ClassFormat.InPerson)
    {
        var start = DateTimeOffset.UtcNow.AddDays(2);
        return ScheduleSlot.CreateHostingRequestDraft(Teacher, Studio, "Гостьове заняття", new TimeRange(start, start.AddHours(1)), 10, "Hatha", 20000, "Опис", format);
    }

    [Fact]
    public void ReviseHostingRequestDraft_ReplacesTheContent_AndKeepsOwnerOrganiserTenantAndStatus()
    {
        var draft = DraftWithTime();
        var id = draft.Id;
        var start = DateTimeOffset.UtcNow.AddDays(5);
        var terms = new PaymentTerms(PaymentTiming.Prepay, TrialOfferKind.Free, 0);

        draft.ReviseHostingRequestDraft(" Нова назва ", new TimeRange(start, start.AddHours(2)), 8, " Yin ", 15000, " Інше ", ClassFormat.InPerson, null, terms);

        Assert.Equal(id, draft.Id);
        Assert.Equal("Нова назва", draft.Title);
        Assert.Equal(new TimeRange(start, start.AddHours(2)), draft.TimeRange);
        Assert.Equal(8, draft.Capacity);
        Assert.Equal("Yin", draft.Discipline);
        Assert.Equal(15000, draft.PriceKopecks);
        Assert.Equal("Інше", draft.Description);
        Assert.Equal(terms, draft.PaymentTerms);
        Assert.Equal(SlotOwner.Practitioner(Teacher), draft.Owner);
        Assert.Equal(SlotOrganizer.HostStudio(Studio), draft.Organizer);
        Assert.Null(draft.TenantId);
        Assert.Equal(ScheduleSlotStatus.Draft, draft.Status);
    }

    [Fact]
    public void ReviseHostingRequestDraft_WithNoTerms_KeepsTheTermsTheDraftHolds()
    {
        var draft = DraftWithTime();
        var terms = new PaymentTerms(PaymentTiming.Prepay, TrialOfferKind.Free, 0);
        draft.ReviseHostingRequestDraft("Гостьове заняття", null, null, null, null, null, ClassFormat.InPerson, null, terms);

        draft.ReviseHostingRequestDraft("Інша назва", null, null, null, null, null, ClassFormat.InPerson, null, null);

        Assert.Equal(terms, draft.PaymentTerms);
    }

    [Fact]
    public void ReviseHostingRequestDraft_RaisesNoEvent()
    {
        var draft = DraftWithTime();

        draft.ReviseHostingRequestDraft("Інша назва", null, null, null, null, null, ClassFormat.InPerson, null, null);

        Assert.Empty(draft.DomainEvents);
    }

    // A draft may lack its time, seats and discipline; the revision may clear them again, as the wizard does when she empties a step.
    [Fact]
    public void ReviseHostingRequestDraft_MayLeaveEverythingButTheTitleEmpty()
    {
        var draft = DraftWithTime();

        draft.ReviseHostingRequestDraft("Тільки назва", null, null, null, null, null, ClassFormat.InPerson, null, null);

        Assert.Null(draft.TimeRange);
        Assert.Null(draft.Capacity);
        Assert.Null(draft.Discipline);
        Assert.Null(draft.PriceKopecks);
    }

    [Fact]
    public void ReviseHostingRequestDraft_AfterIt_StillCannotBeOpenedForBooking()
    {
        var draft = DraftWithTime();
        var start = DateTimeOffset.UtcNow.AddDays(4);
        draft.ReviseHostingRequestDraft("Гостьове заняття", new TimeRange(start, start.AddHours(1)), 10, "Hatha", null, null, ClassFormat.InPerson, null, null);

        var ex = Assert.Throws<InvalidOperationException>(() => draft.OpenBooking());

        Assert.Equal("schedule.hosting_request_required", ex.Message);
    }

    [Fact]
    public void ReviseHostingRequestDraft_RefusesToChangeTheFormat()
    {
        var draft = DraftWithTime(ClassFormat.InPerson);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            draft.ReviseHostingRequestDraft("Гостьове заняття", null, null, null, null, null, ClassFormat.Online, null, null));

        Assert.Equal("schedule.format_locked", ex.Message);
    }

    [Fact]
    public void ReviseHostingRequestDraft_AllowsALinkOnAnOnlineDraft_AndRefusesOneOnAnInPersonDraft()
    {
        var online = DraftWithTime(ClassFormat.Online);
        online.ReviseHostingRequestDraft("Онлайн", null, null, null, null, null, ClassFormat.Online, "https://meet.example.com/room", null);
        Assert.NotNull(online.MeetingLink);

        var inPerson = DraftWithTime();
        var ex = Assert.Throws<InvalidOperationException>(() =>
            inPerson.ReviseHostingRequestDraft("Офлайн", null, null, null, null, null, ClassFormat.InPerson, "https://meet.example.com/room", null));
        Assert.Equal("schedule.meeting_link_requires_online", ex.Message);
    }

    [Theory]
    [InlineData("", "schedule.slot_title_required")]
    [InlineData("   ", "schedule.slot_title_required")]
    public void ReviseHostingRequestDraft_RefusesAnEmptyTitle(string title, string key)
    {
        var draft = DraftWithTime();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            draft.ReviseHostingRequestDraft(title, null, null, null, null, null, ClassFormat.InPerson, null, null));

        Assert.Equal(key, ex.Message);
        Assert.Equal("Гостьове заняття", draft.Title);
    }

    [Fact]
    public void ReviseHostingRequestDraft_RefusesTheValuesCreateRefuses()
    {
        var draft = DraftWithTime();
        var start = DateTimeOffset.UtcNow.AddDays(3);

        Assert.Equal("schedule.slot_title_too_long",
            Assert.Throws<InvalidOperationException>(() => draft.ReviseHostingRequestDraft(new string('a', 121), null, null, null, null, null, ClassFormat.InPerson, null, null)).Message);
        Assert.Equal("schedule.capacity_invalid",
            Assert.Throws<InvalidOperationException>(() => draft.ReviseHostingRequestDraft("x", null, 0, null, null, null, ClassFormat.InPerson, null, null)).Message);
        Assert.Equal("schedule.price_negative",
            Assert.Throws<InvalidOperationException>(() => draft.ReviseHostingRequestDraft("x", null, null, null, -1, null, ClassFormat.InPerson, null, null)).Message);
        Assert.Equal("schedule.slot_description_too_long",
            Assert.Throws<InvalidOperationException>(() => draft.ReviseHostingRequestDraft("x", null, null, null, null, new string('d', 2001), ClassFormat.InPerson, null, null)).Message);
        Assert.Equal("schedule.slot_invalid_time_range",
            Assert.Throws<InvalidOperationException>(() => draft.ReviseHostingRequestDraft("x", new TimeRange(start, start.AddHours(-1)), null, null, null, null, ClassFormat.InPerson, null, null)).Message);
    }

    // The method is for the request draft only: an ordinary draft, a studio's draft and an opened class are not its subject.
    [Fact]
    public void ReviseHostingRequestDraft_RefusesAnySlotThatIsNotARequestDraft()
    {
        var personal = ScheduleSlot.CreateDraft(null, "Моя", SlotOwner.Practitioner(Teacher));
        var studios = ScheduleSlot.CreateDraft(Studio, "Студійна");

        foreach (var other in new[] { personal, studios })
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                other.ReviseHostingRequestDraft("x", null, null, null, null, null, ClassFormat.InPerson, null, null));
            Assert.Equal("schedule.slot_not_a_hosting_request_draft", ex.Message);
        }
    }
}
