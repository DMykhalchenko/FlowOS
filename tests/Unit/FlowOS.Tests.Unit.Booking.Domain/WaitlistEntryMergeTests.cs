// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #12078 — a merge moves a queue place onto the survivor, of the same kind, once.
public sealed class WaitlistEntryMergeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    private static WaitlistEntry QueuedFor(BookingSubject subject)
    {
        var entry = WaitlistEntry.Join(
            TenantId.New(), subject, SlotId.New(), bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: 2, slotStartUtc: Now.AddDays(1), nowUtc: Now, bookerHasActiveBooking: false);
        entry.ClearDomainEvents();
        return entry;
    }

    [Fact]
    public void MoveSubjectOnMerge_PointsThePlaceAtTheSurvivor_KeepsItsPosition_AndSaysSo()
    {
        var retired = ClientId.New();
        var survivor = ClientId.New();
        var entry = QueuedFor(BookingSubject.OfClient(retired));

        entry.MoveSubjectOnMerge(BookingSubject.OfClient(survivor), Now);

        Assert.Equal(survivor, entry.ClientId);
        Assert.Equal(2, entry.Position);
        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        var raised = Assert.Single(entry.DomainEvents.OfType<WaitlistEntrySubjectReassignedOnMerge>());
        Assert.Equal(BookingSubjectKind.Client, raised.SubjectKind);
        Assert.Equal(retired.Value, raised.RetiredSubjectId);
        Assert.Equal(survivor.Value, raised.SurvivorSubjectId);
    }

    [Fact]
    public void MoveSubjectOnMerge_ToTheSubjectItAlreadyHas_IsANoOp()
    {
        var survivor = ClientId.New();
        var entry = QueuedFor(BookingSubject.OfClient(survivor));

        entry.MoveSubjectOnMerge(BookingSubject.OfClient(survivor), Now);

        Assert.Empty(entry.DomainEvents);
    }

    // #12111 — an offer withdrawn at a merge ends like a refusal: the seat is released and returned, the offer item closes through the declined event.
    [Fact]
    public void WithdrawOfferOnMerge_ClosesTheOffer_AndReturnsItsSeat()
    {
        var entry = QueuedFor(BookingSubject.OfClient(ClientId.New()));
        var seat = BookingId.New();
        Assert.True(entry.TryPromote(membershipValid: true, seat, Now.AddDays(1), Now));
        entry.ClearDomainEvents();

        var returned = entry.WithdrawOfferOnMerge(Now.AddMinutes(5));

        Assert.Equal(seat, returned);
        Assert.Equal(WaitlistStatus.Removed, entry.Status);
        Assert.Equal(WaitlistEntry.MergedDuplicateReason, entry.RemovalReasonCode);
        Assert.Null(entry.PromotedForBookingId);
        Assert.Null(entry.PromotionExpiresAtUtc);
        Assert.Equal(seat, Assert.Single(entry.DomainEvents.OfType<WaitlistPromotionDeclined>()).FreedBookingId);
    }

    [Fact]
    public void WithdrawOfferOnMerge_OfAPlaceWithNoOffer_IsRefused()
    {
        var entry = QueuedFor(BookingSubject.OfClient(ClientId.New()));

        Assert.Equal("booking.invalid_waitlist_transition",
            Assert.Throws<InvalidOperationException>(() => entry.WithdrawOfferOnMerge(Now)).Message);
    }

    [Fact]
    public void MoveSubjectOnMerge_AcrossKinds_IsRefused()
    {
        var entry = QueuedFor(BookingSubject.OfClient(ClientId.New()));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            entry.MoveSubjectOnMerge(BookingSubject.OfActor(PlatformActorId.New()), Now));

        Assert.Equal("booking.waitlist_subject_kind_mismatch", ex.Message);
        Assert.Empty(entry.DomainEvents);
    }
}
