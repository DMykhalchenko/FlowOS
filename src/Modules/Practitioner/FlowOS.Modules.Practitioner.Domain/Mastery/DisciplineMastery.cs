// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.Mastery;

// Per-actor, per-discipline mastery — the "how much have they practised" axis of the avatar aura
// (TRC-AVATAR-001, avatar-nebula-ring.md §Growth).
//
// This is NOT the Довіра ledger and must never become one (RES-007: "Mastery and trust are different in
// kind and must never be merged in one mechanism"). Consequences that are easy to get wrong:
//   • Mastery is fed by a BACKGROUND consumer of a completed occurrence. The ledger forbids exactly that
//     (trust.system_actor_prohibited, invariant 3) — which is why this counter cannot be ledger entries.
//   • Mastery is a running total that only ever ascends. It has no decay, no negative, and no floor logic
//     borrowed from the ledger; trust-economy.md §1/§5/§6 scope the ledger alone and are untouched here.
//   • Withdrawing a DECLARATION does not erase what was practised. PractitionerProfile.RemoveDiscipline
//     removes the claim, never the accumulated units — mastery is "height reached" (RES-007), so there is
//     deliberately no Remove/Reset path on this aggregate.
public sealed class DisciplineMastery : IPlatformOwned, IHasDomainEvents
{
    // The grant a discipline carries from the moment it is declared, before any event is completed, so a
    // newly declared discipline has aura weight immediately (#4005).
    //
    // It is ONE unit — deliberately not the 26 of FlowAvatar.razor's Ambient floor, despite #4008 citing
    // that number. There, 26 is a floor on the single GLOBAL Practice scalar that sets filament count;
    // here the value is an ADDITIVE PER-DISCIPLINE term inside a proportional blend, where 26 units means
    // "26 completed events". Reusing it made two declared-but-unpractised disciplines (52) outweigh twenty
    // genuinely conducted occurrences (46), so the dominant element named a discipline the person had
    // never practised. A declaration is worth one event's weight: enough to be visible, not enough to
    // outvote real practice. FlowAvatar's own global floor still renders the novice cloud.
    public const int BaseUnitsOnDeclaration = 1;

    private readonly List<DisciplineMasteryUnit> _units = [];
    private readonly List<object> _domainEvents = [];

    public DisciplineMasteryId Id { get; private set; }

    public PlatformActorId ActorId { get; private set; }

    public IReadOnlyList<DisciplineMasteryUnit> Units => _units.AsReadOnly();

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private DisciplineMastery() { }

    private DisciplineMastery(DisciplineMasteryId id, PlatformActorId actorId)
    {
        Id = id;
        ActorId = actorId;
    }

    public static DisciplineMastery Open(PlatformActorId actorId)
    {
        var mastery = new DisciplineMastery(DisciplineMasteryId.New(), actorId);
        mastery._domainEvents.Add(new DisciplineMasteryOpened(actorId, DateTimeOffset.UtcNow));
        return mastery;
    }

    public int UnitsFor(string disciplineName) =>
        FindUnit(disciplineName)?.Units ?? 0;

    // Idempotent: re-declaring a discipline already practised must not reset it to the base value, which
    // would silently destroy accumulated mastery on any profile save that re-sends the discipline set.
    public void GrantBaseUnits(string disciplineName, DateTimeOffset at)
    {
        var name = Normalize(disciplineName);
        if (FindUnit(name) is not null)
            return;

        _units.Add(new DisciplineMasteryUnit(name, BaseUnitsOnDeclaration, at));
        _domainEvents.Add(new DisciplineMasteryBaseGranted(ActorId, name, BaseUnitsOnDeclaration, at));
    }

    // +1 per completed event (avatar-nebula-ring.md §Growth).
    //
    // This does NOT dedupe: outbox delivery is at-least-once, and an in-memory check against the actor's
    // credit history is both unbounded and a race — two concurrent deliveries can both observe "not yet
    // credited". Dedupe is a MasteryOccurrenceCredit row behind a unique index on (ActorId, OccurrenceRef, DisciplineKey),
    // enforced by the database, which is the only layer that can actually refuse the second writer.
    public void RecordCompletedOccurrence(MasteryOccurrenceRef occurrenceRef, string disciplineName, DateTimeOffset at)
    {
        var name = Normalize(disciplineName);
        var unit = FindUnit(name);
        if (unit is null)
        {
            // An occurrence can be conducted in a discipline the actor never declared. The practice still
            // happened, so it still counts — the base grant just arrives with the first event rather than
            // with a declaration.
            unit = new DisciplineMasteryUnit(name, BaseUnitsOnDeclaration, at);
            _units.Add(unit);
            _domainEvents.Add(new DisciplineMasteryBaseGranted(ActorId, name, BaseUnitsOnDeclaration, at));
        }

        unit.Increment(at);
        _domainEvents.Add(new DisciplineMasteryIncremented(ActorId, name, unit.Units, occurrenceRef, at));
    }

    public void ClearDomainEvents() => _domainEvents.Clear();

    private DisciplineMasteryUnit? FindUnit(string disciplineName) =>
        _units.FirstOrDefault(u => string.Equals(u.DisciplineName, disciplineName, StringComparison.OrdinalIgnoreCase));

    private static string Normalize(string disciplineName)
    {
        if (string.IsNullOrWhiteSpace(disciplineName))
            throw new InvalidOperationException("mastery.discipline_name_required");

        return disciplineName.Trim();
    }
}
