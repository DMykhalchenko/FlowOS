// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Gamification.Domain.Aggregates;

/// <summary>
/// Record of a reward granted to a subject (DEC-248 item 4). Idempotency is enforced by a unique
/// (tenant, subject kind, subject, source) constraint in persistence (DEC-154 item 3).
/// </summary>
public sealed class RewardGrant : INullableTenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public RewardGrantId Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public GamificationSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }
    public GamificationSubject Subject => new(SubjectKind, SubjectId);
    public RewardId RewardId { get; private set; }
    public int PointsSpent { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public DateTimeOffset GrantedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private RewardGrant() { }

    private RewardGrant(
        RewardGrantId id, TenantId? tenantId, GamificationSubject subject,
        RewardId rewardId, int pointsSpent, string source, DateTimeOffset grantedAt)
    {
        Id = id; TenantId = tenantId; SubjectKind = subject.Kind; SubjectId = subject.Id;
        RewardId = rewardId; PointsSpent = pointsSpent; Source = source; GrantedAt = grantedAt;
    }

    public static RewardGrant Grant(
        TenantId? tenantId, GamificationSubject subject, RewardId rewardId, int pointsSpent, string source, DateTimeOffset now)
    {
        subject.EnsureTenantPairing(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var grant = new RewardGrant(RewardGrantId.New(), tenantId, subject, rewardId, pointsSpent, source, now);
        grant._events.Add(new RewardGranted(tenantId, grant.Id, subject, rewardId, pointsSpent, now));
        return grant;
    }

    // DEC-137 §4 — see Achievement.MoveSubjectOnMerge.
    public bool MoveSubjectOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (SubjectKind != GamificationSubjectKind.PlatformActor || SubjectId != retired.Value)
            return false;

        SubjectId = survivor.Value;
        return true;
    }
}
