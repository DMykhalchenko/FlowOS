// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// D52-X10b (#7673, layer 8) — what makes a class confidential BY DEFAULT is not Scheduling's to know (the taxonomy says which discipline is, the flag says whether the rule is on, and from layer 9 the leader's profile says which
// audiences are): the composition root answers. Scheduling asks once per class and writes the answer on the slot, so every reader asks the slot and none asks the taxonomy.
public interface IConfidentialClassDefaults
{
    // True when a class of this discipline and audience, led by this person, is confidential by default: its discipline is a confidential one, or the class is for one of the audiences that are (#7671), or the leader declared one (D52-X10 Q1). False while
    // Release.Scheduling.ConfidentialClass is off, so nothing changes for anyone until the owner turns it on.
    Task<bool> ForClassAsync(string? discipline, IReadOnlyList<string> classAudiences, Guid leaderActorId, CancellationToken cancellationToken);
}

public static class ConfidentialDefaultStamp
{
    // Only ever turns the default ON, and only where the leader owns the data (R2; a space-owned class with an instructor is a later decision, D52-X10a C): a class whose discipline is edited after people booked it must not
    // open up, and the leader has no way to take the default off. A host built without the port stamps nothing.
    public static async Task ApplyAsync(ScheduleSlot slot, IConfidentialClassDefaults? defaults, CancellationToken cancellationToken)
    {
        if (defaults is not null && slot.Owner.Kind == SlotOwnerKind.Practitioner
            && await defaults.ForClassAsync(slot.Discipline, slot.Audiences, slot.Owner.Id, cancellationToken).ConfigureAwait(false))
            slot.SetConfidentialByDefault(true);
    }
}
