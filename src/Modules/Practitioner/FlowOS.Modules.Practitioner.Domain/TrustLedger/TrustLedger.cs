using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// Constitutional invariants (TRC-TRUST-ECONOMY-001, DEC-017, DEC-023):
// §1 Acts only        — balance changes only through RecordAct; no background corrections.
// §2 Shared act       — signaller must be a listed participant; system may not call RecordAct.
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

    // §1 §2 §3 — the only path to changing balance; enforces shared-act invariant.
    // `weights` no longer drives any ledger transition after the D1 milestone removal;
    // it is retained on the signature until #1095 replaces RecordAct with AppendActEntry
    // (D3, config-resolved delta — no caller-supplied weight).
    public void RecordAct(
        TrustActType actType,
        decimal baseDelta,
        decimal multiplier,
        PlatformActorId signaller,
        IReadOnlyList<PlatformActorId> participants,
        TrustActWeights weights)
    {
        // §2 — signaller must be a direct participant in this act.
        if (!participants.Contains(signaller))
            throw new InvalidOperationException("trust.signaller_must_be_participant");

        // §2 — at least two participants required for a shared act.
        if (participants.Count < 2)
            throw new InvalidOperationException("trust.shared_act_requires_two_participants");

        // §1 — multiplier must not be zero (zero-multiplier acts produce no delta and are meaningless).
        if (multiplier == 0m)
            throw new InvalidOperationException("trust.multiplier_cannot_be_zero");

        var entry = new TrustLedgerEntry(
            TrustLedgerEntryId.New(),
            actType,
            baseDelta,
            multiplier,
            participants,
            signaller,
            DateTimeOffset.UtcNow);

        // §6 — append only; no entry is ever removed from _entries.
        _entries.Add(entry);

        _domainEvents.Add(new ActRecorded(
            Id, entry.Id, ActorId, actType, entry.EffectiveDelta, entry.OccurredAt));
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
