// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

/// <summary>#6812 — a slot-format answer fixed by the test, so a membership test states which kind of session it books.</summary>
internal sealed class FixedSlotFormat(bool isIndividual) : ISlotFormatLookup
{
    public static readonly FixedSlotFormat Group = new(false);
    public static readonly FixedSlotFormat Individual = new(true);

    public Task<bool> IsIndividualAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) =>
        Task.FromResult(isIndividual);
}
