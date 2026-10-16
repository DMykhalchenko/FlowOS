// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #6978 / DEC-163 — the pure half of the join-link read: given the class and two facts about the viewer (which
// Scheduling and Booking each own, and which only this layer can compose), may the link be shown now? Split out so
// the rule is unit-tested without a database; OnlineJoinClient only gathers the facts.
//
// A confirmed participant sees the link inside the join window (ScheduleSlot.TryRevealMeetingLink). The host and
// the class's instructor see it with no window — they must be able to open the room early — but never on a
// cancelled class. Every other viewer gets the one undifferentiated NotAvailable.
internal static class OnlineJoinDecision
{
    public static OnlineJoinResult Decide(ScheduleSlot slot, bool viewerIsHost, bool viewerIsConfirmedParticipant, DateTimeOffset nowUtc)
    {
        if (slot.Format != ClassFormat.Online || slot.MeetingLink is not { } link
            || !(viewerIsHost || viewerIsConfirmedParticipant))
            return OnlineJoinResult.NotAvailable;

        if (slot.Status == ScheduleSlotStatus.Cancelled)
            return new OnlineJoinResult(OnlineJoinState.Closed);

        if (viewerIsHost)
            return new OnlineJoinResult(OnlineJoinState.Revealed, link);

        if (slot.TryRevealMeetingLink(nowUtc, out var revealed))
            return new OnlineJoinResult(OnlineJoinState.Revealed, revealed);

        var opensAt = slot.ScheduledRange.StartUtc - ScheduleSlot.MeetingLinkUnlockLead;
        return nowUtc < opensAt
            ? new OnlineJoinResult(OnlineJoinState.NotYetOpen, OpensAtUtc: opensAt)
            : new OnlineJoinResult(OnlineJoinState.Closed);
    }
}
