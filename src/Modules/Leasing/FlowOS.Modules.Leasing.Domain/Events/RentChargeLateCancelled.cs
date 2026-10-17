// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Domain.Events;

// A rental was cancelled AFTER its free-cancel window, so the obligation stays (D18-LC, DEC-237). The status does not change — the
// charge is still Due and the landlord still settles or waives it — this only records that the cancellation was late, so the list can
// say «пізнє скасування» and the sum can stay visible.
public sealed record RentChargeLateCancelled(
    RentChargeId RentChargeId,
    TenantId TenantId,
    RentPayer Payer,
    string ReasonCode,
    DateTimeOffset LateCancelledAt,
    DateTimeOffset OccurredAt);
