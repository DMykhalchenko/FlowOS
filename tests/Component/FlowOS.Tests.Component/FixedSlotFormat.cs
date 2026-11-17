// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

/// <summary>#6812/#7409 — a slot-areas answer fixed by the test, so a membership test states which kind of class it books.</summary>
internal sealed class FixedSlotFormat(PlanScope areas) : ISlotFormatLookup
{
    public static readonly FixedSlotFormat Group = new(PlanScope.Group);
    public static readonly FixedSlotFormat Individual = new(PlanScope.Individual);

    public Task<bool> IsIndividualAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) =>
        Task.FromResult(areas.HasFlag(PlanScope.Individual));

    public Task<PlanScope> AreasAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) =>
        Task.FromResult(areas);
}
