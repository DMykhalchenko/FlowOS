// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Domain.Events;

public sealed record RentalTermsSet(
    RentalTermsId RentalTermsId,
    TenantId TenantId,
    Guid? HallId,
    bool IsRentable,
    DateTimeOffset OccurredAt,
    bool BecameRentable = false);
