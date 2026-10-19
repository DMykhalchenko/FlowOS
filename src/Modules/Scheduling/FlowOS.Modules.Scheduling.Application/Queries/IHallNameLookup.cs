// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Queries;

// The name of each of a SET of halls, in one round-trip and across tenants. A screen that lists rows about halls of several spaces — a rental
// request is about a hall of the LANDLORD's space, and the person reading it may be the renter — needs a name and nothing else. A hall that
// does not exist is absent from the result.
//
// CROSS-TENANT BY DESIGN, and safe only on one precondition: the ids come from rows the caller was ALREADY allowed to read (the person's own
// action items). It is not a way to find a hall by guessing an id, and a caller must not feed it ids from a request.
public interface IHallNameLookup
{
    Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(
        IReadOnlyCollection<Guid> hallIds, CancellationToken cancellationToken);
}
