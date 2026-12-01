// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #7347 / DEC-385 (owner 2026-10-28) — the new time of a moved class is the host's to choose, and the form opens with a suggestion: a week on, the same time (and the same
// length, which a moved class keeps). `Free` says whether its hall and instructor are free then: when they are not the form opens with no date and says so.
public sealed record SuggestNewTimeQuery(TenantId? TenantId, ScheduleSlotId SlotId, DateTimeOffset NowUtc, PlatformActorId? RequestingActorId = null);

// `Title` and `WasStartUtc` are the heading of the form: the class and the time it was moved from.
public sealed record NewTimeSuggestionDto(DateTimeOffset StartUtc, DateTimeOffset EndUtc, bool Free, string Title, DateTimeOffset WasStartUtc);

public sealed class SuggestNewTimeHandler
{
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);

    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository? _halls;
    private readonly ILeasedHostGrantRepository? _leases;

    public SuggestNewTimeHandler(IScheduleSlotRepository repository, IHallRepository? halls = null, ILeasedHostGrantRepository? leases = null)
    {
        _repository = repository;
        _halls = halls;
        _leases = leases;
    }

    public async Task<NewTimeSuggestionDto> HandleAsync(SuggestNewTimeQuery query, CancellationToken cancellationToken)
    {
        var slot = await SlotOwnership.FindAsync(_repository, query.TenantId, query.SlotId, query.RequestingActorId, cancellationToken, allowRentedHall: true).ConfigureAwait(false);
        if (slot.Status != Domain.Entities.ScheduleSlotStatus.MovedPending)
            throw new InvalidOperationException("schedule.slot_not_moved_pending");

        var range = slot.ScheduledRange;
        var length = range.EndUtc - range.StartUtc;

        // A class moved long ago would suggest a week from a time already behind us: step on until the suggestion is ahead.
        var start = range.StartUtc + Week;
        while (start <= query.NowUtc)
            start += Week;
        var end = start + length;

        try
        {
            // #11718 — a class in a hall the person rents is suggested only a time their rental covers; when it does not, the form opens with no date, as for a hall that is not free.
            if (query.TenantId is null && slot.TenantId is { } venue && slot.HallId is { } rentedHall)
            {
                if (_halls is null || _leases is null)
                    throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Schedule.NoLeaseForHall);

                await LeasedHallCoverage
                    .EnsureAsync(_halls, _leases, query.RequestingActorId!.Value, new PlannedLeasedHall(venue, rentedHall), start, end, cancellationToken)
                    .ConfigureAwait(false);
            }

            await SlotAvailabilityGuard.EnsureAvailableAsync(_repository, slot.TenantId, start, end, slot.HallId, slot.InstructorId, slot.Id, cancellationToken)
                .ConfigureAwait(false);
            return new NewTimeSuggestionDto(start, end, Free: true, slot.Title, range.StartUtc);
        }
        catch (InvalidOperationException ex) when (ex.Message is FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Schedule.HallUnavailable
            or FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Schedule.InstructorUnavailable
            or FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Schedule.NoLeaseForHall)
        {
            return new NewTimeSuggestionDto(start, end, Free: false, slot.Title, range.StartUtc);
        }
    }
}
