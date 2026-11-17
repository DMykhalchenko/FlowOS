// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Domain.Events;

// The grant is live. It carries the whole authorisation — hall, window, rate — because its consumer is a
// projection into a Scheduling-local read model (DEC-098): Scheduling must be able to answer "is this
// actor leased here right now" without asking Leasing anything at request time, the same discipline
// PractitionerAvailability already follows.
//
// ForRentalWindow (#7918): true when the window is a confirmed hall rental, whose hours are taken; false for a standing grant, which
// only lets the grantee create classes inside it. The occupancy read paints only the former.
public sealed record HostLeaseActivated(
    HostLeaseId HostLeaseId,
    TenantId TenantId,
    PlatformActorId GranteeActorId,
    Guid? HallId,
    DateTimeOffset EffectiveFromUtc,
    DateTimeOffset EffectiveToUtc,
    long RateKopecks,
    bool ForRentalWindow,
    DateTimeOffset OccurredAt);
