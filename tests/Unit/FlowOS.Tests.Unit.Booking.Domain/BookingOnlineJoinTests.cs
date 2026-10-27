// SPDX-License-Identifier: Apache-2.0
using System.Linq;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #7368 (DEC-232 item 3, DEC-233) — the online-join fact recorded on the booking so OnlineJoined is published.
// The window check and the host/participant distinction live in Scheduling/Web, not here; this suite proves the
// aggregate's own three jobs: raise once, stay idempotent, refuse a non-confirmed booking — and the leak guard.
public sealed class BookingOnlineJoinTests
{
    private static BookingAggregate ConfirmedBooking(TenantId tenantId, ClientId clientId, SlotId slotId)
    {
        var booking = BookingAggregate.Create(
            tenantId, clientId, slotId, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        return booking;
    }

    [Fact]
    public void MarkOnlineJoined_OnConfirmedBooking_RaisesOnlineJoinedWithTheBookingsFacts()
    {
        var tenantId = TenantId.New();
        var clientId = ClientId.New();
        var slotId = SlotId.New();
        var booking = ConfirmedBooking(tenantId, clientId, slotId);
        var now = DateTimeOffset.UtcNow;

        booking.MarkOnlineJoined(now);

        var joined = booking.DomainEvents.OfType<OnlineJoined>().Single();
        Assert.Equal(tenantId, joined.TenantIdOrNull);
        Assert.Equal(booking.Id, joined.BookingId);
        Assert.Equal(booking.Subject, joined.Subject);
        Assert.Equal(slotId, joined.SlotId);
        Assert.Equal(now, joined.JoinedAtUtc);
        Assert.Equal(now, booking.OnlineJoinedAtUtc);
    }

    [Fact]
    public void MarkOnlineJoined_SecondCall_IsIdempotent_RaisesNothingNew()
    {
        var booking = ConfirmedBooking(TenantId.New(), ClientId.New(), SlotId.New());
        var first = DateTimeOffset.UtcNow;

        booking.MarkOnlineJoined(first);
        booking.MarkOnlineJoined(first.AddMinutes(5));

        Assert.Single(booking.DomainEvents.OfType<OnlineJoined>());
        // The first join's moment stands — a second tap neither re-raises nor moves the recorded time.
        Assert.Equal(first, booking.OnlineJoinedAtUtc);
    }

    [Fact]
    public void MarkOnlineJoined_OnUnconfirmedBooking_Throws()
    {
        // Created but not confirmed — still Requested, so the join must be refused.
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.MarkOnlineJoined(DateTimeOffset.UtcNow));

        Assert.Equal("booking.online_join_requires_confirmed", ex.Message);
        Assert.Null(booking.OnlineJoinedAtUtc);
        Assert.Empty(booking.DomainEvents.OfType<OnlineJoined>());
    }

    // DEC-163 item 4 / DEC-232 item 3 — the meeting link is NEVER carried in an event. The assembly-wide
    // MeetingLinkLeakGuardTests scans only Scheduling + Web, so this Booking-module event needs its own guard.
    // Catches the link by TYPE (MeetingLink/Uri) AND by NAME hint, so a link smuggled as a plain string
    // (e.g. a later `string JoinUrl` / `string Room`) fails here too — not only a typed MeetingLink member.
    [Fact]
    public void OnlineJoined_CarriesNoMeetingLink()
    {
        // Not "join": the event's own JoinedAtUtc legitimately contains it. The hints below name the LINK.
        string[] nameHints = ["link", "url", "uri", "href", "room", "meeting", "zoom"];

        var linkish = typeof(OnlineJoined).GetProperties()
            .Where(p => p.PropertyType == typeof(MeetingLink)
                || p.PropertyType == typeof(Uri)
                || p.PropertyType.Name.Contains("MeetingLink", StringComparison.Ordinal)
                || nameHints.Any(h => p.Name.Contains(h, StringComparison.OrdinalIgnoreCase)))
            .Select(p => p.Name)
            .ToList();

        Assert.Empty(linkish);
    }
}
