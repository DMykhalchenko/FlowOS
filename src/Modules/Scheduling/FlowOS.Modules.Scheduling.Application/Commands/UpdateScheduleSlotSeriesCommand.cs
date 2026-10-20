// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #7317 E3 (owner 2026-10-20) — «Змінити це й наступні заняття»: the edit made to ONE class of a series, applied to it and to every later class of the same
// RecurrenceGroupId. The series is not an aggregate (each class is an independent ScheduleSlot sharing a group id), so this is a loop over the ordinary single
// edit, which keeps every guard of it (availability, instructor calendar, format, started-class) per class instead of re-stating them here.
//
// `Anchor` is the edit exactly as the single-class form would send it, for the class the person opened. What the other classes take from it:
//   - the fields every class shares (title, discipline, seats, price, description, cover, hall, instructor, event type, meeting link);
//   - the TIME as a shift of the studio's wall clock — «18:00 → 19:00, a day later» — and not as a UTC difference, so a class on the other side of a daylight-saving
//     change still starts at the new local hour.
// Payment terms are NOT carried: they are locked per class by that class's own bookings (DEC-250), a fact only the anchor's caller states.
public sealed record UpdateScheduleSlotSeriesCommand(UpdateScheduleSlotCommand Anchor);

// One later class the edit could not be applied to, and why — the person is told «M з N конфліктують (причина)», the rest was changed.
public sealed record SeriesEditConflict(ScheduleSlotId SlotId, DateTimeOffset StartUtc, string ReasonKey);

public sealed record SeriesEditResult(ScheduleSlotDto Anchor, IReadOnlyList<ScheduleSlotDto> Changed, IReadOnlyList<SeriesEditConflict> Conflicts)
{
    // The later classes the edit set out to change: those it changed plus those it could not.
    public int Considered => Changed.Count + Conflicts.Count;
}

public sealed class UpdateScheduleSlotSeriesHandler
{
    private readonly UpdateScheduleSlotHandler _single;
    private readonly IScheduleSlotRepository _repository;
    private readonly IScheduleTimeZone? _zone;
    private readonly TimeProvider _clock;

    public UpdateScheduleSlotSeriesHandler(
        UpdateScheduleSlotHandler single,
        IScheduleSlotRepository repository,
        IScheduleTimeZone? zone = null,
        TimeProvider? clock = null)
    {
        _single = single;
        _repository = repository;
        _zone = zone;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<SeriesEditResult> HandleAsync(UpdateScheduleSlotSeriesCommand command, CancellationToken cancellationToken)
    {
        var anchorCommand = command.Anchor;
        var anchor = await FindAnchorAsync(anchorCommand, cancellationToken).ConfigureAwait(false);
        var oldStart = anchor.TimeRange?.StartUtc ?? throw new InvalidOperationException("schedule.slot_not_found");

        // A class that belongs to no series has no «following»: the caller asked the wrong command, say so rather than quietly editing one.
        if (anchor.RecurrenceGroupId is not { } groupId)
            throw new InvalidOperationException("schedule.slot_not_in_series");

        var zone = _zone?.Zone ?? TimeZoneInfo.Utc;
        var shift = LocalDateTime(anchorCommand.StartUtc, zone) - LocalDateTime(oldStart, zone);
        var duration = anchorCommand.EndUtc - anchorCommand.StartUtc;

        var followers = await SlotSeries.FollowingAsync(_repository, anchor, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);

        // The class the person opened goes first and alone: if IT is refused, nothing else is touched and the refusal is theirs to read.
        var anchorDto = await _single.HandleAsync(anchorCommand, cancellationToken).ConfigureAwait(false);

        var changed = new List<ScheduleSlotDto>();
        var conflicts = new List<SeriesEditConflict>();
        foreach (var follower in followers)
        {
            var followerStart = follower.TimeRange!.Value.StartUtc;
            var newStart = ToUtc(LocalDateTime(followerStart, zone) + shift, zone);

            try
            {
                changed.Add(await _single.HandleAsync(
                    anchorCommand with
                    {
                        SlotId = follower.Id,
                        StartUtc = newStart,
                        EndUtc = newStart + duration,
                        PaymentTerms = null,
                    },
                    cancellationToken).ConfigureAwait(false));
            }
            catch (InvalidOperationException refusal)
            {
                conflicts.Add(new SeriesEditConflict(follower.Id, followerStart, refusal.Message));
            }
        }

        return new SeriesEditResult(anchorDto, changed, conflicts);
    }

    private async Task<ScheduleSlot> FindAnchorAsync(UpdateScheduleSlotCommand command, CancellationToken cancellationToken)
        => (command.TenantId is { } tenantId
                ? await _repository.FindAsync(command.SlotId, tenantId, cancellationToken).ConfigureAwait(false)
                : await _repository.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false))
            ?? throw new InvalidOperationException("schedule.slot_not_found");

    // The studio's wall clock at an instant, with no zone attached: the unit a «same hour, next day» shift is measured in.
    private static DateTime LocalDateTime(DateTimeOffset instant, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(instant, zone).DateTime;

    // A wall-clock time back to an instant. An hour that does not exist (the spring-forward gap) is read by the platform with the standard offset, which is the same
    // instant as the first hour that does exist — 03:30 in the gap is 04:30 after it. An hour that happens twice (the autumn fall-back) takes its first occurrence — the
    // class starts at the earlier of the two, as a person reading the clock would expect.
    private static DateTimeOffset ToUtc(DateTime local, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        var offset = zone.IsAmbiguousTime(unspecified) ? zone.GetAmbiguousTimeOffsets(unspecified).Max() : zone.GetUtcOffset(unspecified);
        return new DateTimeOffset(unspecified, offset).ToUniversalTime();
    }
}
