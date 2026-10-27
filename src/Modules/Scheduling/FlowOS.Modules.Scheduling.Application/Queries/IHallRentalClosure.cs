// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// D16-R6 / DEC-380 — «Свій розклад має пріоритет», OFF: a CONFIRMED rental closes its window to the studio's own classes. Scheduling does not know Leasing,
// so the question is a port answered in Web from Leasing's RentalTerms and its confirmed requests, the mirror of Leasing's IHallWindowAvailability.
// True means: the hall's terms say the own schedule does not win, and a confirmed rental overlaps the window. A hall with no terms, or with the setting
// on, is never closed — which is exactly how every hall behaved before the setting.
public interface IHallRentalClosure
{
    Task<bool> IsClosedByRentalAsync(TenantId studioTenantId, HallId hallId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken);
}
