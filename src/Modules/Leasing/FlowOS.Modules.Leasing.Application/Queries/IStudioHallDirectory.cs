// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Leasing.Application.Queries;

// The halls a studio holds. Halls are Scheduling's, which Leasing must not reference, so this is a port the Web layer answers (the
// composition IHallWindowAvailability uses). Leasing needs the list because «the studio's rentable halls» is a count over the halls
// that EXIST: a default row (no hall) makes every hall without a row of its own rentable, and only the list says how many that is.
public interface IStudioHallDirectory
{
    // In the studio's own, STABLE order (the order Scheduling lists its halls in). Halls that share a «rentable since» are ranked by it.
    Task<IReadOnlyList<Guid>> ListHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken);
}
