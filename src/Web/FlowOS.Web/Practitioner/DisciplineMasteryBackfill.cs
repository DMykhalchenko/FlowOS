// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Commands;

namespace FlowOS.Web.Practitioner;

// One-time backfill (#4018, follow-up to #4008/DEC-077): DisciplineMastery starts EMPTY against a history
// that already exists — every occurrence sealed before OccurrenceSealedMasteryHandler existed credited
// nobody. This replays that history through the exact same command the live handler uses, so a re-run
// (or the live handler later reprocessing a redelivered outbox message) cannot double-count an occurrence
// — RecordDisciplineMasteryIncrementHandler's idempotency (the DB unique index on (ActorId,
// OccurrenceRef)) is what makes both safe, not anything this class does itself.
//
// Lives in the Web composition root for the same reason OccurrenceSealedMasteryHandler does: Practitioner
// must not reference Attendance (AGENTS.md).
internal static class DisciplineMasteryBackfill
{
    internal static async Task RunAsync(
        IActOccurrenceRepository occurrences,
        RecordDisciplineMasteryIncrementHandler increment,
        CancellationToken cancellationToken = default)
    {
        var sealedOccurrences = await occurrences.FindAllSealedWithDisciplineAsync(cancellationToken).ConfigureAwait(false);

        foreach (var occurrence in sealedOccurrences)
        {
            var discipline = occurrence.Discipline!;

            // EVERY present participant is credited, mirroring OccurrenceSealedMasteryHandler exactly —
            // the teacher practised the class they ran and the student practised the class they attended.
            var credited = occurrence.Parts
                .Where(p => p.Fulfilment == PartFulfilment.Present && p.Subject is not null)
                .Select(p => p.Subject!.Value.Opaque)
                .Distinct();

            foreach (var actorId in credited)
            {
                await increment.HandleAsync(
                    new RecordDisciplineMasteryIncrementCommand(
                        new PlatformActorId(actorId),
                        discipline,
                        occurrence.Id.Value),
                    cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
