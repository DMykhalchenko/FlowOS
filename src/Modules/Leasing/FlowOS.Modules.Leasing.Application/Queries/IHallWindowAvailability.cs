// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Leasing.Application.Queries;

// What Leasing cannot know: whether a hall is really the studio's and whether the studio itself already uses it in that
// window. Both live in Scheduling, which Leasing must not reference, so the question is a port and the Web layer answers it
// (the same composition LeasedHostGrantOnLeaseActivatedHandler uses). Throws a typed domain error when the window is not free:
// `schedule.hall_not_found` for a hall that is not this tenant's, `schedule.hall_unavailable` for one that overlaps a class of
// the studio's own. It does NOT know the hall's opening hours: no such notion exists in the model yet (see the PR notes).
public interface IHallWindowAvailability
{
    Task EnsureFreeAsync(
        TenantId landlordTenantId, Guid hallId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken);
}
