// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Domain.Events;

// OccurrenceRef is opaque payload: Leasing must not know what a slot or an occurrence IS (DEC-096), so
// the ref travels as the string its raiser minted ("slot-<guid>" / "occurrence-<guid>"), the same
// discipline Order.SubjectRefs uses.
public sealed record RentChargeRecorded(
    RentChargeId RentChargeId,
    TenantId TenantId,
    RentPayer Payer,
    HostLeaseId LeaseId,
    string OccurrenceRef,
    long AmountKopecks,
    DateTimeOffset OccurredAt);
