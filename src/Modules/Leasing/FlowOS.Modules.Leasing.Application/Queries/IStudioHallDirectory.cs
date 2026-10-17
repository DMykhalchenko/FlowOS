// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Leasing.Application.Queries;

// The halls a studio holds. Halls are Scheduling's, which Leasing must not reference, so this is a port the Web layer answers (the
// composition IHallWindowAvailability uses). Leasing needs the list because «the studio's rentable halls» is a count over the halls
// that EXIST: a default row (no hall) makes every hall without a row of its own rentable, and only the list says how many that is.
public interface IStudioHallDirectory
{
    // In the order Scheduling lists the studio's halls in, which TODAY is alphabetical by NAME: stable from call to call, but a rename can move
    // a hall in it. Halls that share a «rentable since» (one shared default row) are ranked by this order, so which of them a lowered limit keeps
    // follows the names until a hall has a creation time to order by (#7876).
    Task<IReadOnlyList<Guid>> ListHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken);
}
