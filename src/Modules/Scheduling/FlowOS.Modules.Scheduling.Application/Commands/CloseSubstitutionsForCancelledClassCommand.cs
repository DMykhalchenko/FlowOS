// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #13506 — a class was cancelled: the requests with nothing left to answer are closed. A request about one class goes with it; one about a series stays while the
// series still has a class ahead, and goes when the last one is cancelled, in whatever order.
public sealed record CloseSubstitutionsForCancelledClassCommand(TenantId TenantId, ScheduleSlotId SlotId);

public sealed class CloseSubstitutionsForCancelledClassHandler
{
    private readonly ISubstitutionRequestRepository _requests;
    private readonly IScheduleSlotRepository _slots;
    private readonly TimeProvider _clock;

    public CloseSubstitutionsForCancelledClassHandler(ISubstitutionRequestRepository requests, IScheduleSlotRepository slots, TimeProvider clock)
    {
        _requests = requests;
        _slots = slots;
        _clock = clock;
    }

    public async Task<int> HandleAsync(CloseSubstitutionsForCancelledClassCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var cancelled = await _slots.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false);

        var candidates = new List<SubstitutionRequest>();
        if (await _requests.FindPendingForSlotAsync(command.TenantId, command.SlotId, cancellationToken).ConfigureAwait(false) is { } own)
            candidates.Add(own);
        if (cancelled?.RecurrenceGroupId is { } group)
        {
            var series = await _requests.ListPendingForSeriesAsync(command.TenantId, group, cancellationToken).ConfigureAwait(false);
            candidates.AddRange(series.Where(r => candidates.All(c => c.Id != r.Id)));
        }

        var closed = 0;
        foreach (var request in candidates)
        {
            if (request.Scope == SubstitutionScope.WholeSeries && await SeriesStillHasAClassAsync(request, command.TenantId, now, cancellationToken).ConfigureAwait(false))
                continue;

            if (request.CloseForCancelledClass(now))
                closed++;
        }

        if (closed > 0)
            await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return closed;
    }

    private async Task<bool> SeriesStillHasAClassAsync(SubstitutionRequest request, TenantId tenant, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await _slots.FindAsync(request.SlotId, tenant, cancellationToken).ConfigureAwait(false) is not { } anchor)
            return false;

        if (anchor.Status != ScheduleSlotStatus.Cancelled)
            return true;

        return (await SlotSeries.FollowingAsync(_slots, anchor, now, cancellationToken).ConfigureAwait(false)).Count > 0;
    }
}
