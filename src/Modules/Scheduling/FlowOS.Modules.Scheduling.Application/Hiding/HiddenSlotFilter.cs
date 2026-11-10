// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Hiding;

/// <summary>
/// #9975, DEC-139 — what a PUBLIC schedule read leaves out when a person is hidden everywhere (an account lock, level <see cref="HidingLevels.Everywhere"/>): every class that person owns, organises or leads.
/// </summary>
/// <remarks>
/// <para>
/// <b>Who a class «belongs to»</b>: the practitioner who owns it (<see cref="SlotOwner"/>), the teacher who organised it (<c>OrganisingTeacherActorId</c>, a visiting teacher in a studio's hall) and the person linked to the roster
/// instructor who leads it. A studio-owned class led by a locked teacher is left out whole, not shown without its teacher: the class is a promise that this person will be there.
/// This reading of DEC-139 item 2 («hides from feed, schedule and discover») is the assumption the owner told us to proceed on; it is one function, so it is also the one place to change.
/// </para>
/// <para>
/// <b>Fail closed</b>: while the projection is not seeded (<see cref="HiddenActorSet.NotReady"/>) the answer is an empty list, not the full one (item 8).
/// </para>
/// </remarks>
public static class HiddenSlotFilter
{
    public static Task<IReadOnlyList<ScheduleSlot>> WithoutHiddenAsync(
        IReadOnlyList<ScheduleSlot> slots,
        ISchedulingHiddenActors hiddenActors,
        IStudioInstructorRepository instructors,
        CancellationToken cancellationToken) =>
        WithoutHiddenAsync(slots, hiddenActors, instructors, HidingLevels.Everywhere, cancellationToken);

    /// <summary>
    /// The same filter at a chosen level (DEC-139): a surface that is a CATALOGUE of people and classes (the class catalogue,
    /// #9976) drops everyone hidden at <see cref="HidingLevels.Catalogue"/> or above, where the public schedules drop only
    /// those hidden everywhere.
    /// </summary>
    public static async Task<IReadOnlyList<ScheduleSlot>> WithoutHiddenAsync(
        IReadOnlyList<ScheduleSlot> slots,
        ISchedulingHiddenActors hiddenActors,
        IStudioInstructorRepository instructors,
        int level,
        CancellationToken cancellationToken)
    {
        if (slots.Count == 0)
            return slots;

        var hidden = await hiddenActors.GetAsync(level, cancellationToken).ConfigureAwait(false);
        if (!hidden.Ready)
            return [];

        if (hidden.Hidden.Count == 0)
            return slots;

        var instructorIds = slots.Where(s => s.InstructorId.HasValue).Select(s => s.InstructorId!.Value).Distinct().ToList();
        var linkedActorByInstructor = instructorIds.Count == 0
            ? new Dictionary<StudioInstructorId, PlatformActorId?>()
            : (await instructors.GetByIdsAsync(instructorIds, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id, i => i.LinkedActorId);

        return [.. slots.Where(slot => !IsHidden(slot, hidden, linkedActorByInstructor))];
    }

    private static bool IsHidden(ScheduleSlot slot, HiddenActorSet hidden, IReadOnlyDictionary<StudioInstructorId, PlatformActorId?> linkedActorByInstructor)
    {
        if (slot.Owner.Kind == SlotOwnerKind.Practitioner && hidden.Hides(new PlatformActorId(slot.Owner.Id)))
            return true;

        if (slot.OrganisingTeacherActorId is { } organiser && hidden.Hides(organiser))
            return true;

        return slot.InstructorId is { } instructorId
               && linkedActorByInstructor.TryGetValue(instructorId, out var linked)
               && linked is { } actor
               && hidden.Hides(actor);
    }
}
