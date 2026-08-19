// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Gamification.Domain.Aggregates;

/// <summary>
/// Append-only points ledger entry. Balance is the sum of a client's deltas.
/// Idempotency is enforced by a unique (tenant, source) constraint in persistence.
/// </summary>
public sealed class PointTransaction : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public PointTransactionId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public AchievementClientId ClientId { get; private set; }
    public int Delta { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private PointTransaction() { }

    private PointTransaction(
        PointTransactionId id, TenantId tenantId, AchievementClientId clientId,
        int delta, string source, string reason, DateTimeOffset occurredAt)
    {
        Id = id; TenantId = tenantId; ClientId = clientId;
        Delta = delta; Source = source; Reason = reason; OccurredAt = occurredAt;
    }

    public static PointTransaction Award(
        TenantId tenantId, AchievementClientId clientId, int points, string source, string reason, DateTimeOffset now)
    {
        if (points <= 0)
            throw new InvalidOperationException("gamification.points_must_be_positive");
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var tx = new PointTransaction(PointTransactionId.New(), tenantId, clientId, points, source, reason ?? string.Empty, now);
        tx._events.Add(new PointsAwarded(tenantId, tx.Id, clientId, points, source, now));
        return tx;
    }

    public static PointTransaction Spend(
        TenantId tenantId, AchievementClientId clientId, int points, string source, string reason, DateTimeOffset now)
    {
        if (points <= 0)
            throw new InvalidOperationException("gamification.points_must_be_positive");
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        return new PointTransaction(PointTransactionId.New(), tenantId, clientId, -points, source, reason ?? string.Empty, now);
    }
}
