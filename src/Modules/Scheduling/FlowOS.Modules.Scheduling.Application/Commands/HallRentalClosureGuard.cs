// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// D16-R6 / DEC-380 — asked by every path that fixes a STUDIO-owned class into a hall and a time. Only the studio's own class: a teacher's class inside the window they
// rented is owned by the teacher (a hall-scoped lease) and must be written, whatever the setting says. A hall-less or online class has no window to close, and a
// handler built without the port (the seed scenarios) asks nothing, as it never did.
internal static class HallRentalClosureGuard
{
    public static async Task EnsureOpenAsync(
        IHallRentalClosure? closure,
        SlotOwner? owner,
        TenantId? tenantId,
        HallId? hallId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        CancellationToken cancellationToken)
    {
        // A null owner is the default one — the venue, i.e. the studio — until the aggregate stamps it; only a PRACTITIONER owner (a teacher on a lease) is exempt.
        if (closure is null || tenantId is not { } tenant || hallId is not { } hall || owner is { Kind: not SlotOwnerKind.Studio })
            return;

        if (await closure.IsClosedByRentalAsync(tenant, hall, startUtc, endUtc, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Schedule.WindowRented);
    }
}
