// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Gamification.Domain.Aggregates;

// DEC-154 items 1–2 — the subject is a CRM client (a studio's plan: the tenant is present) or a platform
// actor (a teacher's plan: no tenant, DEC-011). INullableTenantOwned is the declaration; the pairing is
// held in Create and in a CHECK constraint, not left to callers.
public sealed class Achievement : INullableTenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public AchievementId Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public GamificationSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }
    public GamificationSubject Subject => new(SubjectKind, SubjectId);
    public AchievementType Type { get; private set; }
    public bool IsUnlocked { get; private set; }
    public DateTimeOffset? UnlockedAt { get; private set; }
    public string? TriggerRef { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private Achievement() { }

    private Achievement(AchievementId id, TenantId? tenantId, GamificationSubject subject, AchievementType type)
    {
        Id = id; TenantId = tenantId; SubjectKind = subject.Kind; SubjectId = subject.Id; Type = type;
    }

    public static Achievement Create(TenantId? tenantId, GamificationSubject subject, AchievementType type)
    {
        subject.EnsureTenantPairing(tenantId);
        return new(AchievementId.New(), tenantId, subject, type);
    }

    /// <summary>
    /// Unlocks this achievement. Idempotent — returns false if already unlocked.
    /// </summary>
    public bool Unlock(string triggerRef, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(triggerRef);

        if (IsUnlocked) return false;

        IsUnlocked = true;
        UnlockedAt = now;
        TriggerRef = triggerRef;
        _events.Add(new AchievementUnlocked(TenantId, Id, Subject, Type, triggerRef, now));
        return true;
    }

    // DEC-137 §4 — the orchestrated account merge re-points a retired platform actor's rows at the survivor.
    // A client subject is never moved: a CRM ClientId sharing the retired actor's Guid is not that person (ADR-0019).
    public bool MoveSubjectOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (SubjectKind != GamificationSubjectKind.PlatformActor || SubjectId != retired.Value)
            return false;

        SubjectId = survivor.Value;
        return true;
    }

    // #7486 / DEC-277 item 5 — the host merged two clients of a studio: the retired client's achievement follows its person onto the survivor. Only a Client-kind
    // subject moves (ADR-0019); the caller has already asked whether the survivor holds the same type, because (tenant, subject, type) is unique.
    public bool MoveClientOnMerge(Guid retiredClientId, Guid survivorClientId)
    {
        if (SubjectKind != GamificationSubjectKind.Client || SubjectId != retiredClientId)
            return false;

        SubjectId = survivorClientId;
        return true;
    }
}
