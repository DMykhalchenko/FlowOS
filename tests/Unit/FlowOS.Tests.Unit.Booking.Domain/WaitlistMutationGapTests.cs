// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #8671 — the waitlist survivors of the Stryker.NET run on the Booking domain, left out of BookingMutationGapTests until the #8781 stack
// landed: the guards and boundaries of WaitlistEntry and the personal-data description of its six events. Each test fails when its mutant
// is applied. WaitlistEntry and the events read no clock; every instant is passed in, as an offset from one anchor.
public sealed class WaitlistMutationGapTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset ClassStart = new(2026, 11, 2, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset JoinedAt = ClassStart - TimeSpan.FromDays(2);
    private static readonly DateTimeOffset PromotedAt = ClassStart - TimeSpan.FromDays(1);

    private sealed class Recorder : IPersonalDataWriter, IPersonalDataRecord
    {
        public PersonalDataSubject Subject { get; private set; }
        public string Section { get; private set; } = string.Empty;
        public Dictionary<string, string?> Fields { get; } = new(StringComparer.Ordinal);

        public IPersonalDataRecord About(PersonalDataSubject subject, string section)
        {
            Subject = subject;
            Section = section;
            return this;
        }

        public IPersonalDataRecord Field(string name, string? value)
        {
            Fields[name] = value;
            return this;
        }

        public IPersonalDataRecord Field(string name, DateTimeOffset value) => Field(name, value.ToString("O"));
    }

    private static Recorder Describe(ICarriesPersonalData evt)
    {
        var recorder = new Recorder();
        evt.Describe(recorder);
        return recorder;
    }

    private static WaitlistEntry Queued(BookingSubject subject, bool bookerIsSlotInstructor = false) =>
        WaitlistEntry.Join(
            Tenant, subject, SlotId.New(), bookerIsSlotInstructor, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: ClassStart, nowUtc: JoinedAt, bookerHasActiveBooking: false);

    private static WaitlistEntry QueuedClient() => Queued(BookingSubject.OfClient(ClientId.New()));

    private static WaitlistEntry Promoted()
    {
        var entry = QueuedClient();
        entry.TryPromote(membershipValid: true, BookingId.New(), ClassStart, PromotedAt);
        return entry;
    }

    [Fact]
    public void TryPromote_AtTheExactStartInstant_IsRefusedAsStarted_AndLeavesTheEntryQueued()
    {
        var entry = QueuedClient();
        entry.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(
            () => entry.TryPromote(membershipValid: true, BookingId.New(), ClassStart, nowUtc: ClassStart));

        Assert.Equal("booking.class_already_started", ex.Message);
        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Null(entry.PromotedAtUtc);
        Assert.Null(entry.PromotionExpiresAtUtc);
        Assert.Empty(entry.DomainEvents);
    }

    [Fact]
    public void TryPromote_OneTickBeforeTheStart_Promotes_AndTheOfferEndsAtTheStart()
    {
        var entry = QueuedClient();
        var now = ClassStart.AddTicks(-1);

        var promoted = entry.TryPromote(membershipValid: true, BookingId.New(), ClassStart, now);

        Assert.True(promoted);
        Assert.Equal(WaitlistStatus.Promoted, entry.Status);
        Assert.Equal(now, entry.PromotedAtUtc);
        Assert.Equal(ClassStart, entry.PromotionExpiresAtUtc);
    }

    [Fact]
    public void Join_ByAnActor_AsTheSlotInstructor_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Queued(BookingSubject.OfActor(PlatformActorId.New()), bookerIsSlotInstructor: true));

        Assert.Equal("booking.instructor_cannot_book_own_class", ex.Message);
    }

    // The client overload asks first and then delegates: an instructor who is also refused by a later gate is told about the instructor rule.
    [Fact]
    public void Join_ByAClient_AsTheSlotInstructor_IsRefusedBeforeTheOtherGatesAreAsked()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => WaitlistEntry.Join(
                Tenant, ClientId.New(), SlotId.New(), bookerIsSlotInstructor: true, slotAtCapacity: true, duplicateWaitlistEntry: false,
                slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: ClassStart, nowUtc: JoinedAt, bookerHasActiveBooking: false,
                tenantBookingClosed: true));

        Assert.Equal("booking.instructor_cannot_book_own_class", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\n")]
    [InlineData(null)]
    public void Remove_WithABlankReason_IsRefused_AndLeavesTheEntryQueued(string? reasonCode)
    {
        var entry = QueuedClient();
        entry.ClearDomainEvents();

        Assert.ThrowsAny<ArgumentException>(() => entry.Remove(reasonCode!, JoinedAt.AddHours(1)));

        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Null(entry.RemovedAtUtc);
        Assert.Null(entry.RemovalReasonCode);
        Assert.Empty(entry.DomainEvents);
    }

    [Fact]
    public void CloseBecauseClassCancelled_OnAQueuedEntry_RemovesIt_WithTheClassCancelledReason_AndRaisesOneEvent()
    {
        var client = ClientId.New();
        var entry = Queued(BookingSubject.OfClient(client));
        entry.ClearDomainEvents();
        var at = JoinedAt.AddHours(5);

        entry.CloseBecauseClassCancelled(at);

        Assert.Equal(WaitlistStatus.Removed, entry.Status);
        Assert.Equal(at, entry.RemovedAtUtc);
        Assert.Equal("class_cancelled", entry.RemovalReasonCode);
        var removed = Assert.Single(entry.DomainEvents.OfType<WaitlistEntryRemoved>());
        Assert.Equal(
            new WaitlistEntryRemoved(Tenant, entry.Id, client, entry.SlotId, "class_cancelled", at, BookingSubjectKind.Client),
            removed);
    }

    [Fact]
    public void CloseBecauseClassCancelled_OnAPromotedEntry_WithdrawsTheOffer_AndReleasesTheSeat()
    {
        var entry = Promoted();
        entry.ClearDomainEvents();
        Assert.NotNull(entry.PromotionExpiresAtUtc);
        Assert.NotNull(entry.PromotedForBookingId);
        var at = PromotedAt.AddMinutes(10);

        entry.CloseBecauseClassCancelled(at);

        Assert.Equal(WaitlistStatus.Removed, entry.Status);
        Assert.Equal(at, entry.RemovedAtUtc);
        Assert.Equal("class_cancelled", entry.RemovalReasonCode);
        Assert.Null(entry.PromotionExpiresAtUtc);
        Assert.Null(entry.PromotedForBookingId);
        var removed = Assert.Single(entry.DomainEvents.OfType<WaitlistEntryRemoved>());
        Assert.Equal("class_cancelled", removed.ReasonCode);
        Assert.Equal(at, removed.OccurredAtUtc);
    }

    [Fact]
    public void CloseBecauseClassCancelled_OnAnActorsEntry_TheEventCarriesTheActorKind()
    {
        var actor = PlatformActorId.New();
        var entry = Queued(BookingSubject.OfActor(actor));

        entry.CloseBecauseClassCancelled(JoinedAt.AddHours(1));

        var removed = Assert.Single(entry.DomainEvents.OfType<WaitlistEntryRemoved>());
        Assert.Equal(BookingSubjectKind.PlatformActor, removed.SubjectKind);
        Assert.Equal(actor.Value, removed.ClientId.Value);
    }

    public static TheoryData<string> NotLiveStates => new() { "Removed", "Accepted" };

    [Theory]
    [MemberData(nameof(NotLiveStates))]
    public void CloseBecauseClassCancelled_OnAnEntryThatLeftTheQueue_IsRefused_AndRaisesNothing(string state)
    {
        var entry = state == "Removed" ? QueuedClient() : Promoted();
        if (state == "Removed")
            entry.Remove("client_requested", JoinedAt.AddHours(1));
        else
            entry.AcceptPromotion(PromotedAt.AddMinutes(1));
        var status = entry.Status;
        entry.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() => entry.CloseBecauseClassCancelled(PromotedAt.AddHours(1)));

        Assert.Equal("booking.invalid_waitlist_transition", ex.Message);
        Assert.Equal(status, entry.Status);
        Assert.Empty(entry.DomainEvents);
    }

    public static TheoryData<string, Func<BookingSubject, object>, string, string?> WaitlistEvents => new()
    {
        {
            nameof(WaitlistEntryCreated),
            s => new WaitlistEntryCreated(Tenant, EntryId, new ClientId(s.Id), Slot, 3, JoinedAt, s.Kind),
            "Created", null
        },
        {
            nameof(WaitlistPromoted),
            s => new WaitlistPromoted(Tenant, EntryId, new ClientId(s.Id), Slot, JoinedAt, JoinedAt.AddHours(2), s.Kind),
            "Promoted", null
        },
        {
            nameof(WaitlistPromotionExpired),
            s => new WaitlistPromotionExpired(Tenant, EntryId, new ClientId(s.Id), Slot, BookingId.New(), JoinedAt, s.Kind),
            "PromotionExpired", null
        },
        {
            nameof(WaitlistPromotionAccepted),
            s => new WaitlistPromotionAccepted(Tenant, EntryId, new ClientId(s.Id), Slot, JoinedAt, s.Kind),
            "PromotionAccepted", null
        },
        {
            nameof(WaitlistPromotionDeclined),
            s => new WaitlistPromotionDeclined(Tenant, EntryId, new ClientId(s.Id), Slot, BookingId.New(), JoinedAt, s.Kind),
            "PromotionDeclined", null
        },
        {
            nameof(WaitlistEntryRemoved),
            s => new WaitlistEntryRemoved(Tenant, EntryId, new ClientId(s.Id), Slot, "client_requested", JoinedAt, s.Kind),
            "Removed", "client_requested"
        },
    };

    private static readonly WaitlistEntryId EntryId = WaitlistEntryId.New();
    private static readonly SlotId Slot = SlotId.New();

    [Theory]
    [MemberData(nameof(WaitlistEvents))]
    public void AWaitlistEvent_DescribesItself_AboutAClient(string _, Func<BookingSubject, object> make, string status, string? reasonCode)
    {
        var client = ClientId.New();

        var described = Describe((ICarriesPersonalData)make(BookingSubject.OfClient(client)));

        Assert.Equal("booking.waitlist", described.Section);
        Assert.Equal(PersonalDataSubject.Client(Tenant, client.Value), described.Subject);
        Assert.Equal(ExpectedFields(status, reasonCode), described.Fields);
    }

    [Theory]
    [MemberData(nameof(WaitlistEvents))]
    public void AWaitlistEvent_DescribesItself_AboutTheActor_NotAClientOfTheSameId(string _, Func<BookingSubject, object> make, string status, string? reasonCode)
    {
        var actor = PlatformActorId.New();

        var described = Describe((ICarriesPersonalData)make(BookingSubject.OfActor(actor)));

        Assert.Equal("booking.waitlist", described.Section);
        Assert.Equal(PersonalDataSubject.Actor(actor), described.Subject);
        Assert.NotEqual(PersonalDataSubject.Client(Tenant, actor.Value), described.Subject);
        Assert.Equal(ExpectedFields(status, reasonCode), described.Fields);
    }

    private static Dictionary<string, string?> ExpectedFields(string status, string? reasonCode)
    {
        var fields = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["entry_id"] = EntryId.Value.ToString(),
            ["slot_id"] = Slot.Value.ToString(),
            ["status"] = status,
            ["occurred_at"] = JoinedAt.ToString("O"),
        };
        if (reasonCode is not null)
            fields["reason_code"] = reasonCode;
        return fields;
    }
}
