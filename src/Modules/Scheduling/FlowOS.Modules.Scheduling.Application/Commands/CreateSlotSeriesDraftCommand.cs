// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #8531 — the event wizard's «Чернетка» of a repeating class. The lenient counterpart of CreateSlotSeriesCommand: the same occurrences
// (one RecurrenceGroupId, the same pattern), but each is a draft, so the discipline, the price and the hall may still be missing. The
// time is required — a series is nothing without its first start — and so is the end of the pattern.
public sealed record CreateSlotSeriesDraftCommand(
    TenantId? TenantId,
    string Title,
    PlatformActorId? CreatedByActorId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    RecurrenceFrequency Frequency,
    DateTimeOffset? UntilUtc = null,
    int? OccurrenceCount = null,
    int? Capacity = null,
    string? Discipline = null,
    HallId? HallId = null,
    StudioInstructorId? InstructorId = null,
    long? PriceKopecks = null,
    string? Description = null,
    ClassFormat Format = ClassFormat.InPerson,
    string? MeetingLink = null,
    PaymentTerms? PaymentTerms = null,
    // #7476 — copied into every occurrence of the series.
    string? WhatToBring = null,
    // D52-G1 (#9684) — as on CreateSlotSeriesCommand: the picked days replace the rule (Frequency, OccurrenceCount and UntilUtc are not read), one draft per start.
    IReadOnlyList<DateTimeOffset>? ExplicitStartsUtc = null,
    // D52-B1 (#10300) — copied into every occurrence; each is checked on its own.
    MinBookingsRule? MinBookings = null,
    // #13155 (D52-X104) — «Нагадати»: the minimum below which the leader is reminded; never together with MinBookings. Null = no reminder.
    int? RemindBelow = null,
    // #7673 — see CreateScheduleSlotCommand.Confidential.
    bool Confidential = false,
    // «Для кого» (#7671): the audiences the class is for. Null is none.
    IReadOnlyList<string>? Audiences = null,
    // #7669 — the class as parts, as CreateScheduleSlotCommand.Parts; null = no parts given. Practice and leader are checked here, as they are when the class is made whole.
    IReadOnlyList<SlotPartInput>? Parts = null,
    // #13378 — the class these drafts are a copy of; see ScheduleSlot.CopiedFrom.
    ScheduleSlotId? CopiedFrom = null);

public sealed class CreateSlotSeriesDraftHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader? _taxonomy;
    private readonly IStudioInstructorRepository? _roster;
    private readonly IScheduleTimeZone? _zone;

    // Optional so a draft with no parts is built as before; one WITH parts and nothing to check them against fails closed.
    public CreateSlotSeriesDraftHandler(IScheduleSlotRepository repository, IHallRepository halls, IScheduleTimeZone? zone = null, IDisciplineTaxonomyReader? taxonomy = null, IStudioInstructorRepository? roster = null)
    {
        _taxonomy = taxonomy;
        _roster = roster;
        _repository = repository;
        _halls = halls;
        _zone = zone;
    }

    // Only what a draft can already be wrong about is checked, as in CreateScheduleSlotDraftHandler; the checks of the create path
    // (taxonomy, availability, the online quota) run when an occurrence is opened. The occurrences are written in ONE save.
    public async Task<IReadOnlyList<ScheduleSlotId>> HandleAsync(CreateSlotSeriesDraftCommand command, CancellationToken cancellationToken)
    {
        IReadOnlyList<DateTimeOffset>? picked = null;
        if (command.ExplicitStartsUtc is { } explicitStarts)
        {
            picked = CreateSlotSeriesHandler.PickedStarts(explicitStarts, _zone?.Zone ?? TimeZoneInfo.Utc);
        }
        else
        {
            if (!Enum.IsDefined(command.Frequency))
                throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceFrequencyInvalid);

            if (command.OccurrenceCount is null && command.UntilUtc is null)
                throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceEndRequired);

            if (command.OccurrenceCount is int count)
            {
                if (count < 1)
                    throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceCountInvalid);
                if (count > CreateSlotSeriesHandler.MaxOccurrences)
                    throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceCountExceedsMax);
            }

            if (command.OccurrenceCount is null && command.UntilUtc is DateTimeOffset until && until < command.StartUtc)
                throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceUntilBeforeStart);
        }

        if (command.TenantId is null && command.CreatedByActorId is null)
            throw new InvalidOperationException("schedule.slot_owner_required");

        if (command.HallId is { } hallId && command.TenantId is { } tenantId)
        {
            _ = await _halls.FindAsync(hallId, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
        }

        var owner = command.TenantId is null ? SlotOwner.Practitioner(command.CreatedByActorId!.Value) : (SlotOwner?)null;
        var groupId = Guid.NewGuid();
        var duration = command.EndUtc - command.StartUtc;
        var parts = command.Parts is null
            ? null
            : await SlotPartsResolver.ResolveAsync(
                command.Parts, command.TenantId, _taxonomy ?? throw new InvalidOperationException("schedule.discipline_unknown"), _roster, cancellationToken).ConfigureAwait(false);

        var slots = new List<ScheduleSlot>();

        foreach (var start in picked ?? CreateSlotSeriesHandler.StartsOf(command.StartUtc, command.Frequency, command.OccurrenceCount, command.UntilUtc, _zone?.Zone))
        {
            var draft = ScheduleSlot.CreateDraft(
                command.TenantId, command.Title, owner, new TimeRange(start, start + duration), command.Capacity, command.Discipline,
                command.HallId, command.InstructorId, command.PriceKopecks, command.Description, command.Format, command.MeetingLink,
                paymentTerms: command.PaymentTerms, recurrenceGroupId: groupId, parts: parts);
            if (command.CopiedFrom is { } source)
                draft.NoteCopiedFrom(source);
            draft.SetWhatToBring(command.WhatToBring);
            draft.ApplyLowAttendanceRule(command.MinBookings, command.RemindBelow);
            draft.SetAudiences(command.Audiences ?? []);
            if (command.Confidential)
                draft.SetConfidential(true, leaderOwnsTheData: draft.Owner.Kind == SlotOwnerKind.Practitioner, hasBookings: false);
            slots.Add(draft);
        }

        foreach (var slot in slots)
            await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return [.. slots.Select(s => s.Id)];
    }
}
