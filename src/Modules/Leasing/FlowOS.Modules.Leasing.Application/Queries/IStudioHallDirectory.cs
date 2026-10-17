// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Leasing.Application.Queries;

// The halls a studio holds. Halls are Scheduling's, which Leasing must not reference, so this is a port the Web layer answers (the
// composition IHallWindowAvailability uses). Leasing needs the list because «the studio's rentable halls» is a count over the halls
// that EXIST: a default row (no hall) makes every hall without a row of its own rentable, and only the list says how many that is.
public interface IStudioHallDirectory
{
    // Oldest hall first, then by name, then by id (DEC-362 B-3): a hall's creation time never changes, so a rename cannot move it. Halls that
    // share a «rentable since» (one shared default row) are ranked by this order, so a lowered limit keeps the halls longest in use.
    Task<IReadOnlyList<Guid>> ListHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken);
}
