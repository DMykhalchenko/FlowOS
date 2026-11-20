// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Gamification.Domain.Aggregates;

/// <summary>
/// Append-only points ledger entry. Balance is the sum of a subject's deltas.
/// Idempotency is enforced by a unique (tenant, subject kind, subject, source) constraint in persistence
/// (DEC-154 item 3): a null tenant cannot tell two owners apart, so the subject is part of the key.
/// </summary>
public sealed class PointTransaction : INullableTenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public PointTransactionId Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public GamificationSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }
    public GamificationSubject Subject => new(SubjectKind, SubjectId);
    public int Delta { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private PointTransaction() { }

    private PointTransaction(
        PointTransactionId id, TenantId? tenantId, GamificationSubject subject,
        int delta, string source, string reason, DateTimeOffset occurredAt)
    {
        Id = id; TenantId = tenantId; SubjectKind = subject.Kind; SubjectId = subject.Id;
        Delta = delta; Source = source; Reason = reason; OccurredAt = occurredAt;
    }

    public static PointTransaction Award(
        TenantId? tenantId, GamificationSubject subject, int points, string source, string reason, DateTimeOffset now)
    {
        subject.EnsureTenantPairing(tenantId);
        if (points <= 0)
            throw new InvalidOperationException("gamification.points_must_be_positive");
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var tx = new PointTransaction(PointTransactionId.New(), tenantId, subject, points, source, reason ?? string.Empty, now);
        tx._events.Add(new PointsAwarded(tenantId, tx.Id, subject, points, source, now));
        return tx;
    }

    public static PointTransaction Spend(
        TenantId? tenantId, GamificationSubject subject, int points, string source, string reason, DateTimeOffset now)
    {
        subject.EnsureTenantPairing(tenantId);
        if (points <= 0)
            throw new InvalidOperationException("gamification.points_must_be_positive");
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        return new PointTransaction(PointTransactionId.New(), tenantId, subject, -points, source, reason ?? string.Empty, now);
    }

    // DEC-137 §4 — see Achievement.MoveSubjectOnMerge. The ledger stays append-only: only whose entry it is changes.
    public bool MoveSubjectOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (SubjectKind != GamificationSubjectKind.PlatformActor || SubjectId != retired.Value)
            return false;

        SubjectId = survivor.Value;
        return true;
    }

    // #7486 / DEC-277 item 5 — see Achievement.MoveClientOnMerge. The ledger stays append-only: only whose entry it is changes, and the source stays what it was, so a
    // reversal that names it still finds it.
    public bool MoveClientOnMerge(Guid retiredClientId, Guid survivorClientId)
    {
        if (SubjectKind != GamificationSubjectKind.Client || SubjectId != retiredClientId)
            return false;

        SubjectId = survivorClientId;
        return true;
    }
}
