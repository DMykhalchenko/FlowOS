// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #6978 — the ONLY shape a meeting link leaves the guarded read in. Link is non-null exactly when State is
// Revealed; OpensAtUtc is non-null exactly when State is NotYetOpen. On the MeetingLinkLeakGuardTests allowlist.
public sealed record OnlineJoinResult(OnlineJoinState State, MeetingLink? Link = null, DateTimeOffset? OpensAtUtc = null)
{
    public static readonly OnlineJoinResult NotAvailable = new(OnlineJoinState.NotAvailable);
}
