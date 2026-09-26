// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

// The Teacher facet's «Черга» (#6294): every waitlist entry of the given slots, ANY status — the classes
// the teacher owns or leads, chosen by Scheduling. Cross-tenant by design: see
// IWaitlistRepository.GetBySlotIdsAsync. A venue-less class never has entries (joining a queue needs a
// studio), so for those slots this is always empty rather than a gap.
public sealed record GetWaitlistForSlotsQuery(IReadOnlyCollection<Guid> SlotIds);

public sealed class GetWaitlistForSlotsQueryHandler
{
    private readonly IWaitlistRepository _repository;

    public GetWaitlistForSlotsQueryHandler(IWaitlistRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<WaitlistDto>> HandleAsync(
        GetWaitlistForSlotsQuery query, CancellationToken cancellationToken)
    {
        var entries = await _repository
            .GetBySlotIdsAsync([.. query.SlotIds.Select(id => new SlotId(id))], cancellationToken)
            .ConfigureAwait(false);

        return entries.Select(WaitlistDto.From).ToList();
    }
}
