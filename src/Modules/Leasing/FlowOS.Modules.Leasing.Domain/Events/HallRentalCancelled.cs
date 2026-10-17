// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Domain.Events;

// WasConfirmed distinguishes withdrawing a request nobody had answered from cancelling a rental that was granted: the
// FreeCancelHours is the window the request snapshot at its creation. The
// second has a lease to end and (D18) a class to deal with first. By says which party did it.
public sealed record HallRentalCancelled(
    HallRentalRequestId RequestId,
    TenantId TenantId,
    PlatformActorId RequesterActorId,
    Guid HallId,
    DateTimeOffset WindowStartUtc,
    DateTimeOffset WindowEndUtc,
    int FreeCancelHours,
    RentalParty By,
    bool WasConfirmed,
    string ReasonCode,
    DateTimeOffset OccurredAt);
