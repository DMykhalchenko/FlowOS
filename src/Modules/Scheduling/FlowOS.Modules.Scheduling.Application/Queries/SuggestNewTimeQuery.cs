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

    public SuggestNewTimeHandler(IScheduleSlotRepository repository) => _repository = repository;

    public async Task<NewTimeSuggestionDto> HandleAsync(SuggestNewTimeQuery query, CancellationToken cancellationToken)
    {
        var slot = await SlotOwnership.FindAsync(_repository, query.TenantId, query.SlotId, query.RequestingActorId, cancellationToken).ConfigureAwait(false);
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
            await SlotAvailabilityGuard.EnsureAvailableAsync(_repository, slot.TenantId, start, end, slot.HallId, slot.InstructorId, slot.Id, cancellationToken)
                .ConfigureAwait(false);
            return new NewTimeSuggestionDto(start, end, Free: true, slot.Title, range.StartUtc);
        }
        catch (InvalidOperationException ex) when (ex.Message is FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Schedule.HallUnavailable
            or FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Schedule.InstructorUnavailable)
        {
            return new NewTimeSuggestionDto(start, end, Free: false, slot.Title, range.StartUtc);
        }
    }
}
