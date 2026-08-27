// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Domain.Events;

// The landlord ATTESTS the money arrived; FlowOS moved none of it (DEC-096). A consumer must not read
// this as a payment the platform observed.
public sealed record RentChargeSettled(
    RentChargeId RentChargeId,
    TenantId TenantId,
    RentPayer Payer,
    long AmountKopecks,
    DateTimeOffset OccurredAt);
