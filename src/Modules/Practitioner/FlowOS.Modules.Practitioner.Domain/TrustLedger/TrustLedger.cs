using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// Constitutional invariants (TRC-TRUST-ECONOMY-001, DEC-017, DEC-023):
// §1 Acts only        — balance changes only through AppendActEntry; no background corrections.
// §2 Shared act       — signaller must be a listed subject; system may not call AppendActEntry.
// §3 No subjectivity  — system records the act; only participant calls trigger trust change.
// §4 Non-convertible  — no method converts balance to money or services.
// §5 Non-negative     — floor is zero; TrustLedgerEntry.EffectiveDelta absorbs negatives.
// §6 Immutable ledger — entries are append-only; no update or delete path exists.
// §7 Privacy default  — balance is derivable; raw entry list is not publicly exposed.
public sealed class TrustLedger : IPlatformOwned
{
    private readonly List<TrustLedgerEntry> _entries = [];
    private readonly List<object> _domainEvents = [];

    public TrustLedgerId Id { get; private set; }

    // IPlatformOwned — this ledger belongs to a platform actor, not a tenant.
    public PlatformActorId ActorId { get; private set; }

    // §7 — balance derived on demand, not stored as a mutable field.
    public decimal Balance => _entries.Sum(e => e.EffectiveDelta);

    // Aggregated count — safe to expose publicly (§7: count ≠ raw history).
    public int EntryCount => _entries.Count;

    // §7 — raw entries visible to the owner only; never exposed on public surfaces.
    public IReadOnlyList<TrustLedgerEntry> Entries => _entries.AsReadOnly();

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    // Required by EF Core for materialization.
    private TrustLedger() { }

    private TrustLedger(TrustLedgerId id, PlatformActorId actorId)
    {
        Id = id;
        ActorId = actorId;
    }

    public static TrustLedger Open(PlatformActorId actorId) =>
        new(TrustLedgerId.New(), actorId);

    // §1 §2 §3 — the only path to changing balance; enforces the shared-act invariant.
    // D3: `baseDelta`/`multiplier`/`weightVersion` are resolved by the application handler from
    // governed config (never caller-supplied); the aggregate only appends and enforces invariants.
    public void AppendActEntry(
        TrustActType actType,
        TrustDelta baseDelta,
        TrustMultiplier multiplier,
        TrustSubjectRef signaller,
        IReadOnlyList<TrustSubjectRef> subjects,
        WeightConfigVersion weightVersion)
    {
        // §2 — signaller must be a direct subject of this act.
        if (!subjects.Contains(signaller))
            throw new InvalidOperationException("trust.signaller_must_be_participant");

        // §2 — a shared act needs at least two distinct subjects.
        if (subjects.Distinct().Count() < 2)
            throw new InvalidOperationException("trust.shared_act_requires_two_participants");

        // DEC-027 — M is neutral (1.0) until community governance; reject anything else (e.g. default).
        if (multiplier.Value != 1.0m)
            throw new InvalidOperationException("trust.multiplier_not_neutral");

        var entry = new TrustLedgerEntry(
            TrustLedgerEntryId.New(),
            actType,
            baseDelta.Value,
            multiplier.Value,
            // D2/#1096 swaps entry storage to TrustSubjectRef; the refs are PII-free UUIDs today.
            subjects.Select(s => new PlatformActorId(s.Value)).ToList(),
            new PlatformActorId(signaller.Value),
            DateTimeOffset.UtcNow);

        // §6 — append only; no entry is ever removed from _entries.
        _entries.Add(entry);

        _domainEvents.Add(new ActEntryAppended(
            Id, entry.Id, ActorId, new TrustDelta(entry.EffectiveDelta), weightVersion, entry.OccurredAt));
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
