// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Domain.Events;

public sealed record RentChargeCancelled(
    RentChargeId RentChargeId,
    TenantId TenantId,
    RentPayer Payer,
    string ReasonCode,
    DateTimeOffset OccurredAt);
