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
/// <remarks>
/// A grant is one of two shapes, never both: the redemption of a priced <see cref="Reward"/> (<see cref="RewardId"/> set, points
/// spent) or the outcome of an owner's <see cref="RewardRule"/> (<see cref="RuleId"/> set, nothing spent, #7397). A rule's badge is
/// copied into the grant, so editing the rule later never rewrites what a person was given. A rule's grant is never taken back: the
/// only trigger that can be created, a completed plan, fires after the point where a withdrawal is possible (DEC-369 addendum, owner
/// 2026-10-19), and a revocation with no way to fire was deleted rather than kept for later.
/// </remarks>
public sealed class RewardGrant : INullableTenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public RewardGrantId Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public GamificationSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }
    public GamificationSubject Subject => new(SubjectKind, SubjectId);
    public RewardId? RewardId { get; private set; }
    public RewardRuleId? RuleId { get; private set; }
    public RewardKind? RuleKind { get; private set; }
    public string? BadgeName { get; private set; }
    public string? BadgeIconKey { get; private set; }
    public string? BadgeDescription { get; private set; }
    public int PointsSpent { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public DateTimeOffset GrantedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private RewardGrant() { }

    private RewardGrant(
        RewardGrantId id, TenantId? tenantId, GamificationSubject subject,
        RewardId? rewardId, int pointsSpent, string source, DateTimeOffset grantedAt)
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

    // #7397 — a badge given because an owner's rule fired. Only a badge: points go to the ledger, and a free class and a
    // discount have grants of their own below.
    public static RewardGrant GrantBadgeFromRule(
        TenantId? tenantId, GamificationSubject subject, RewardRuleId ruleId, BadgeSpec badge, string source, DateTimeOffset now)
    {
        subject.EnsureTenantPairing(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var grant = new RewardGrant(RewardGrantId.New(), tenantId, subject, rewardId: null, pointsSpent: 0, source, now)
        {
            RuleId = ruleId,
            RuleKind = RewardKind.Badge,
            BadgeName = badge.Name,
            BadgeIconKey = badge.IconKey,
            BadgeDescription = badge.Description,
        };
        grant._events.Add(new RuleRewardGranted(tenantId, grant.Id, subject, ruleId, badge.Name, now));
        return grant;
    }

    // #7400 — a free class given because a studio's rule fired. The grant records the fact once per source; the membership it entitles to is made
    // from the event by Memberships' composition in Web, so redelivery of either side is harmless.
    public static RewardGrant GrantFreeClassFromRule(
        TenantId tenantId, GamificationSubject subject, RewardRuleId ruleId, int visits, string source, DateTimeOffset now)
    {
        subject.EnsureTenantPairing(tenantId);
        if (subject.Kind != GamificationSubjectKind.Client)
            throw new InvalidOperationException("gamification.free_class_needs_client");
        if (visits < 1)
            throw new InvalidOperationException("gamification.rule_value_invalid");
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var grant = new RewardGrant(RewardGrantId.New(), tenantId, subject, rewardId: null, pointsSpent: 0, source, now)
        {
            RuleId = ruleId,
            RuleKind = RewardKind.FreeClass,
        };
        grant._events.Add(new RuleFreeClassGranted(tenantId, grant.Id, subject, ruleId, visits, now));
        return grant;
    }

    // #8074 — a discount given because a studio's rule fired. The coupon it entitles to is made from the event by Payments' composition in Web.
    public static RewardGrant GrantDiscountFromRule(
        TenantId tenantId, GamificationSubject subject, RewardRuleId ruleId, int percent, string source, DateTimeOffset now)
    {
        subject.EnsureTenantPairing(tenantId);
        if (subject.Kind != GamificationSubjectKind.Client)
            throw new InvalidOperationException("gamification.discount_needs_client");
        if (percent is < 1 or > 100)
            throw new InvalidOperationException("gamification.rule_value_invalid");
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var grant = new RewardGrant(RewardGrantId.New(), tenantId, subject, rewardId: null, pointsSpent: 0, source, now)
        {
            RuleId = ruleId,
            RuleKind = RewardKind.Discount,
        };
        grant._events.Add(new RuleDiscountGranted(tenantId, grant.Id, subject, ruleId, percent, now));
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

    // #7486 / DEC-277 item 5 — see Achievement.MoveClientOnMerge.
    public bool MoveClientOnMerge(Guid retiredClientId, Guid survivorClientId)
    {
        if (SubjectKind != GamificationSubjectKind.Client || SubjectId != retiredClientId)
            return false;

        SubjectId = survivorClientId;
        return true;
    }
}
