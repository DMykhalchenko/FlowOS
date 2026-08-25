// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// TRC-ICAL-FEED-001 (#4403) — SetSessionIncludeInPublicFeed from the task's Command/Query Scope; named
// for the aggregate it actually is (ScheduleSlot, not a "Session" type — the blueprint's prose term for
// the same aggregate, cross-checked against docs/architecture/domain/scheduling-booking-blueprint.md).
public sealed record SetSlotIncludeInPublicFeedCommand(TenantId TenantId, ScheduleSlotId SlotId, bool IncludeInPublicFeed);

public sealed class SetSlotIncludeInPublicFeedHandler
{
    private readonly IScheduleSlotRepository _repository;

    public SetSlotIncludeInPublicFeedHandler(IScheduleSlotRepository repository)
        => _repository = repository;

    public async Task<ScheduleSlotDto> HandleAsync(
        SetSlotIncludeInPublicFeedCommand command,
        CancellationToken cancellationToken)
    {
        var slot = await _repository.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        slot.SetIncludeInPublicFeed(command.IncludeInPublicFeed);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }
}
