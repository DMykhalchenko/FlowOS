// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Gamification.Domain.Aggregates;

/// <summary>
/// Record of a reward granted to a client. Idempotency is enforced by a unique
/// (tenant, source) constraint in persistence.
/// </summary>
public sealed class RewardGrant : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public RewardGrantId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public AchievementClientId ClientId { get; private set; }
    public RewardId RewardId { get; private set; }
    public int PointsSpent { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public DateTimeOffset GrantedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private RewardGrant() { }

    private RewardGrant(
        RewardGrantId id, TenantId tenantId, AchievementClientId clientId,
        RewardId rewardId, int pointsSpent, string source, DateTimeOffset grantedAt)
    {
        Id = id; TenantId = tenantId; ClientId = clientId;
        RewardId = rewardId; PointsSpent = pointsSpent; Source = source; GrantedAt = grantedAt;
    }

    public static RewardGrant Grant(
        TenantId tenantId, AchievementClientId clientId, RewardId rewardId, int pointsSpent, string source, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var grant = new RewardGrant(RewardGrantId.New(), tenantId, clientId, rewardId, pointsSpent, source, now);
        grant._events.Add(new RewardGranted(tenantId, grant.Id, clientId, rewardId, pointsSpent, now));
        return grant;
    }
}
