// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Domain.Mastery;

// The record that one occurrence has already been credited to one actor — the idempotency guarantee for
// "+1 per completed event" under at-least-once outbox delivery.
//
// It is deliberately its OWN entity rather than an owned collection on DisciplineMastery. EF always
// loads owned navigations with their owner, so holding it inside the aggregate meant every profile-hero
// render materialized the actor's entire credit history, and every credit linear-scanned it. Keeping it
// separate makes the read path load only the units and the write path ask one indexed question.
//
// The real guard is the unique index on (ActorId, OccurrenceRef), not the read that precedes the write:
// two concurrent deliveries can both observe "not yet credited", and only the database can refuse the
// second. This mirrors the reasoning already written into BookingConfirmedNotificationHandler.
public sealed class MasteryOccurrenceCredit : IPlatformOwned
{
    public Guid Id { get; private set; }

    public PlatformActorId ActorId { get; private set; }

    public MasteryOccurrenceRef OccurrenceRef { get; private set; }

    public string DisciplineName { get; private set; } = string.Empty;

    public DateTimeOffset CountedAt { get; private set; }

    private MasteryOccurrenceCredit() { }

    public MasteryOccurrenceCredit(
        PlatformActorId actorId,
        MasteryOccurrenceRef occurrenceRef,
        string disciplineName,
        DateTimeOffset countedAt)
    {
        if (string.IsNullOrWhiteSpace(disciplineName))
            throw new InvalidOperationException("mastery.discipline_name_required");

        Id = Guid.NewGuid();
        ActorId = actorId;
        OccurrenceRef = occurrenceRef;
        DisciplineName = disciplineName.Trim();
        CountedAt = countedAt;
    }
}
