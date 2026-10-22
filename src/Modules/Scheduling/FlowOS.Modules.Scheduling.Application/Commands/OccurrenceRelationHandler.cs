// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed class OccurrenceRelationHandler
{
    private readonly IPersonOccurrenceRelationRepository _relations;
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly TimeProvider _clock;

    public OccurrenceRelationHandler(
        IPersonOccurrenceRelationRepository relations, IScheduleSlotRepository slots, IStudioInstructorRepository instructors, TimeProvider clock)
    {
        _relations = relations;
        _slots = slots;
        _instructors = instructors;
        _clock = clock;
    }

    public async Task HandleAsync(SetOccurrenceRelationCommand command, CancellationToken cancellationToken)
    {
        if (!await SetAsync(command.ActorId, command.SlotId, command.Flag, cancellationToken, command.OnlyComing).ConfigureAwait(false))
            return;

        await _relations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task HandleAsync(ClearOccurrenceRelationCommand command, CancellationToken cancellationToken)
    {
        var existing = await _relations.FindAsync(command.ActorId, command.SlotId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
            return;

        Clear(existing, command.Flag);
        await _relations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task HandleAsync(SyncOccurrenceLeadersCommand command, CancellationToken cancellationToken)
    {
        var leaders = await LeadersOfAsync(command.SlotId, cancellationToken).ConfigureAwait(false);

        // Leaders are added BEFORE anything is staged for removal: TryAddAsync saves, and a unique violation on the insert
        // would otherwise roll back the removals saved along with it.
        foreach (var leader in leaders)
            await SetAsync(leader, command.SlotId, OccurrenceRelationFlags.Leads, cancellationToken).ConfigureAwait(false);

        foreach (var row in await _relations.ListBySlotAsync(command.SlotId, cancellationToken).ConfigureAwait(false))
        {
            if (row.Flags.HasFlag(OccurrenceRelationFlags.Leads) && !leaders.Contains(row.ActorId))
                Clear(row, OccurrenceRelationFlags.Leads);
        }

        await _relations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task HandleAsync(SyncComingLeadersOfInstructorCommand command, CancellationToken cancellationToken)
    {
        foreach (var slotId in await _relations.ListComingSlotIdsLedByAsync(command.InstructorId, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false))
            await HandleAsync(new SyncOccurrenceLeadersCommand(slotId), cancellationToken).ConfigureAwait(false);
    }

    public async Task HandleAsync(RemoveOccurrenceRelationsCommand command, CancellationToken cancellationToken)
    {
        foreach (var row in await _relations.ListBySlotAsync(command.SlotId, cancellationToken).ConfigureAwait(false))
            _relations.Remove(row);

        await _relations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task HandleAsync(RefreshOccurrenceStartCommand command, CancellationToken cancellationToken)
    {
        if (await _relations.GetSlotStartUtcAsync(command.SlotId, cancellationToken).ConfigureAwait(false) is not { } start)
            return;

        var now = _clock.GetUtcNow();
        foreach (var row in await _relations.ListBySlotAsync(command.SlotId, cancellationToken).ConfigureAwait(false))
            row.MoveTo(start, now);

        await _relations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // The retired account's rows move to the survivor. A key cannot be updated, so each is added under the survivor (flags
    // joined with any row the survivor already has for that occurrence) and the old one is removed.
    public async Task HandleAsync(ReassignOccurrenceRelationsOnMergeCommand command, CancellationToken cancellationToken)
    {
        var survivor = new PlatformActorId(command.SurvivorAccountId);
        var now = _clock.GetUtcNow();
        foreach (var row in await _relations.ListByActorAsync(new PlatformActorId(command.RetiredAccountId), cancellationToken).ConfigureAwait(false))
        {
            var target = await _relations.FindAsync(survivor, row.SlotId, cancellationToken).ConfigureAwait(false);
            foreach (var flag in Singles(row.Flags))
            {
                if (target is null)
                {
                    var begun = PersonOccurrenceRelation.Begin(survivor, row.SlotId, flag, row.StartUtc, now);
                    target = await _relations.TryAddAsync(begun, cancellationToken).ConfigureAwait(false)
                        ? begun
                        : await _relations.FindAsync(survivor, row.SlotId, cancellationToken).ConfigureAwait(false)
                            ?? throw new InvalidOperationException("scheduling.occurrence_relation_vanished");
                }
                else
                {
                    target.Add(flag, row.StartUtc, now);
                }
            }

            _relations.Remove(row);

            // Saved row by row: the next row's insert saves the context, and a unique violation there must not roll back this one.
            await _relations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task HandleAsync(EraseOccurrenceRelationsCommand command, CancellationToken cancellationToken)
    {
        foreach (var row in await _relations.ListByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false))
            _relations.Remove(row);

        await _relations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // A published class is led by its practitioner owner, by the visiting teacher of a hosted class, and by its instructor when that
    // instructor has an account of their own (DEC-032). A draft is nobody's class and a cancelled one is gone, so they have no leader.
    private async Task<HashSet<PlatformActorId>> LeadersOfAsync(ScheduleSlotId slotId, CancellationToken cancellationToken)
    {
        var leaders = new HashSet<PlatformActorId>();
        var slot = await _slots.FindByIdAsync(slotId, cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.Status is ScheduleSlotStatus.Draft or ScheduleSlotStatus.Cancelled)
            return leaders;

        if (slot.Owner is { Kind: SlotOwnerKind.Practitioner, IsUnowned: false } owner)
            leaders.Add(new PlatformActorId(owner.Id));

        // A visiting teacher's hosted class (SlotHostingRequestConfirmed) is owned by the studio and has no instructor: the teacher is
        // recorded on the slot itself as the one who leads it.
        if (slot.OrganisingTeacherActorId is { } visiting)
            leaders.Add(visiting);

        if (slot.InstructorId is { } instructorId && slot.TenantId is { } tenantId
            && await _instructors.FindAsync(instructorId, tenantId, cancellationToken).ConfigureAwait(false) is { LinkedActorId: { } linked })
            leaders.Add(linked);

        return leaders;
    }

    // False when the slot is unknown: with no start there is nothing to relate the person to.
    private async Task<bool> SetAsync(
        PlatformActorId actorId, ScheduleSlotId slotId, OccurrenceRelationFlags flag, CancellationToken cancellationToken, bool onlyComing = false)
    {
        if (await _relations.GetSlotStartUtcAsync(slotId, cancellationToken).ConfigureAwait(false) is not { } start)
            return false;

        var now = _clock.GetUtcNow();
        if (onlyComing && start < now)
            return false;

        var existing = await _relations.FindAsync(actorId, slotId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            // Another drain may write the same pair first (the outbox is at least once): then the flag joins its row.
            if (await _relations.TryAddAsync(PersonOccurrenceRelation.Begin(actorId, slotId, flag, start, now), cancellationToken).ConfigureAwait(false))
                return true;

            existing = await _relations.FindAsync(actorId, slotId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("scheduling.occurrence_relation_vanished");
        }

        existing.Add(flag, start, now);
        return true;
    }

    private void Clear(PersonOccurrenceRelation row, OccurrenceRelationFlags flag)
    {
        row.Remove(flag, _clock.GetUtcNow());
        if (row.IsEmpty)
            _relations.Remove(row);
    }

    private static IEnumerable<OccurrenceRelationFlags> Singles(OccurrenceRelationFlags flags)
    {
        foreach (var flag in Enum.GetValues<OccurrenceRelationFlags>())
        {
            if (flag != OccurrenceRelationFlags.None && flags.HasFlag(flag))
                yield return flag;
        }
    }
}
