// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Aggregates;

/// <summary>
/// An owner's rule «за що → що» (DEC-248 item 1, D20-R1): when <see cref="Trigger"/> happens enough times
/// (<see cref="Threshold"/>), the subject is given <see cref="Kind"/> of <see cref="Value"/> — or a badge, which is data of the rule.
/// The owner is a studio or a teacher with no studio, the tenant is derived from it exactly as <see cref="Reward"/> does.
/// </summary>
/// <remarks>
/// <see cref="Trigger"/> and <see cref="Kind"/> never change after creation: an award is keyed by the rule that made it, so a rule
/// that changed meaning would be a different rule under the same key, and an edit would stop being prospective. To change one,
/// deactivate the rule and create another. A trust signal is never a trigger (D20-R7, RES-007) — <see cref="RewardTrigger"/> has no
/// member for one and <see cref="Create"/> refuses any value that is not a trigger an owner may choose.
/// </remarks>
public sealed class RewardRule : INullableTenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public RewardRuleId Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public RewardOwnerKind OwnerKind { get; private set; }
    public Guid OwnerId { get; private set; }
    public RewardOwner Owner => new(OwnerKind, OwnerId);
    public RewardTrigger Trigger { get; private set; }
    public int Threshold { get; private set; }
    public RewardKind Kind { get; private set; }
    public int Value { get; private set; }
    public string? BadgeName { get; private set; }
    public string? BadgeIconKey { get; private set; }
    public string? BadgeDescription { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public BadgeSpec? Badge => BadgeName is null ? null : BadgeSpec.Create(BadgeName, BadgeIconKey!, BadgeDescription);

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private RewardRule() { }

    /// <summary>
    /// What an owner of this kind may give (DEC-248 D20-R6, widened by DEC-369 item 6: D20-R6 said a teacher with no studio gets badges
    /// only, and points are allowed too). A pure function of the owner, not a lookup of whether a teacher has a
    /// studio: a free class is a membership and a discount a coupon, and neither can be issued to a person who has no tenant until
    /// Memberships and Payments can name a tenant-less subject. When they can, one row of this table changes.
    /// </summary>
    public static IReadOnlyList<RewardKind> AllowedKinds(RewardOwnerKind ownerKind) => ownerKind switch
    {
        RewardOwnerKind.Studio => [RewardKind.Points, RewardKind.Badge, RewardKind.FreeClass, RewardKind.Discount],
        RewardOwnerKind.Practitioner => [RewardKind.Points, RewardKind.Badge],
        _ => [],
    };

    /// <summary>
    /// How many ACTIVE rules one owner may have (DEC-369 addendum, owner 2026-10-19). One constant and no link to a plan or a tariff; a
    /// deactivated rule does not count, so an owner who reached it deactivates one to make another.
    /// </summary>
    public const int MaxActivePerOwner = 20;

    /// <summary>The check the create command makes with the owner's current count of active rules.</summary>
    public static void EnsureRoomForAnother(int activeRules)
    {
        if (activeRules >= MaxActivePerOwner)
            throw new InvalidOperationException("gamification.rule_limit_reached");
    }

    /// <summary>The triggers an owner may choose. <see cref="RewardTrigger.Enrolled"/> and <see cref="RewardTrigger.StepCompleted"/> stay internal.</summary>
    public static bool IsOwnerSelectable(RewardTrigger trigger) =>
        trigger is RewardTrigger.PlanCompleted or RewardTrigger.Attendances or RewardTrigger.StreakWeeks;

    /// <summary>
    /// Whether something evaluates the trigger today. A rule for one that nothing evaluates would never fire and the owner would be
    /// misled, so creation refuses it until its consumer exists. Attendances are counted since #7398 (the attended-visit ledger) and a
    /// streak of weeks since #7335 (DEC-403), so every trigger an owner may choose is evaluated now.
    /// </summary>
    public static bool IsAvailable(RewardTrigger trigger) =>
        trigger is RewardTrigger.PlanCompleted or RewardTrigger.Attendances or RewardTrigger.StreakWeeks;

    /// <summary>Whether granting the kind is built. A free class is fulfilled by a one-membership grant (#7400), a discount by a coupon in Payments (#8074).</summary>
    public static bool IsFulfilled(RewardKind kind) => kind is RewardKind.Points or RewardKind.Badge or RewardKind.FreeClass or RewardKind.Discount;

    public static RewardRule Create(
        RewardOwner owner, RewardTrigger trigger, int threshold, RewardKind kind, int value, BadgeSpec? badge, DateTimeOffset now)
    {
        if (owner.IsUnowned)
            throw new InvalidOperationException("gamification.rule_owner_required");
        if (!Enum.IsDefined(trigger) || !IsOwnerSelectable(trigger))
            throw new InvalidOperationException("gamification.rule_trigger_not_allowed");
        if (!IsAvailable(trigger))
            throw new InvalidOperationException("gamification.rule_trigger_not_available");
        if (!Enum.IsDefined(kind) || !AllowedKinds(owner.Kind).Contains(kind))
            throw new InvalidOperationException("gamification.rule_reward_kind_not_allowed_for_owner");

        EnsureShape(trigger, threshold, kind, value, badge);

        var rule = new RewardRule
        {
            Id = RewardRuleId.New(),
            OwnerKind = owner.Kind,
            OwnerId = owner.Id,
            TenantId = owner.TenantId,
            Trigger = trigger,
            Kind = kind,
            IsActive = true,
            CreatedAt = now,
        };
        rule.Apply(threshold, value, badge, now);
        rule._events.Add(new RewardRuleCreated(rule.TenantId, rule.Id, owner, trigger, kind, now));
        return rule;
    }

    public void Update(int threshold, int value, BadgeSpec? badge, DateTimeOffset now)
    {
        if (!IsActive)
            throw new InvalidOperationException("gamification.rule_not_active");

        EnsureShape(Trigger, threshold, Kind, value, badge);
        Apply(threshold, value, badge, now);
        _events.Add(new RewardRuleUpdated(TenantId, Id, Owner, Trigger, Kind, now));
    }

    // Idempotent: a rule already off stays off and raises nothing. A deactivated rule is never deleted — awards it made keep naming it.
    public void Deactivate(DateTimeOffset now)
    {
        if (!IsActive)
            return;

        IsActive = false;
        UpdatedAt = now;
        _events.Add(new RewardRuleDeactivated(TenantId, Id, Owner, Trigger, Kind, now));
    }

    // DEC-137 §4 — the orchestrated account merge re-points a retired teacher's rules at the survivor. A studio's rule is never
    // moved: its owner id is a tenant, and a tenant may share the actor's Guid (ADR-0019). No unique key spans the owner, so a move
    // cannot collide.
    public bool MoveOwnerOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (OwnerKind != RewardOwnerKind.Practitioner || OwnerId != retired.Value)
            return false;

        OwnerId = survivor.Value;
        return true;
    }

    private static void EnsureShape(RewardTrigger trigger, int threshold, RewardKind kind, int value, BadgeSpec? badge)
    {
        // A plan is completed once; a count is at least one visit or week.
        var thresholdValid = trigger == RewardTrigger.PlanCompleted ? threshold == 1 : threshold >= 1;
        if (!thresholdValid)
            throw new InvalidOperationException("gamification.rule_threshold_invalid");

        var valueValid = kind switch
        {
            RewardKind.Points => value >= 1,
            RewardKind.FreeClass => value >= 1,
            RewardKind.Discount => value is >= 1 and <= 100,
            RewardKind.Badge => value == 0,
            _ => false,
        };
        if (!valueValid)
            throw new InvalidOperationException(kind == RewardKind.Discount ? "gamification.rule_percent_invalid" : "gamification.rule_value_invalid");

        if (kind == RewardKind.Badge && badge is null)
            throw new InvalidOperationException("gamification.rule_badge_required");
        if (kind != RewardKind.Badge && badge is not null)
            throw new InvalidOperationException("gamification.rule_badge_not_allowed");
    }

    private void Apply(int threshold, int value, BadgeSpec? badge, DateTimeOffset now)
    {
        Threshold = threshold;
        Value = value;
        BadgeName = badge?.Name;
        BadgeIconKey = badge?.IconKey;
        BadgeDescription = badge?.Description;
        UpdatedAt = now;
    }
}
