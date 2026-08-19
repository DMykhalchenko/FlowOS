// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Gamification.Domain.Aggregates;

public sealed class Achievement : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public AchievementId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public AchievementClientId ClientId { get; private set; }
    public AchievementType Type { get; private set; }
    public bool IsUnlocked { get; private set; }
    public DateTimeOffset? UnlockedAt { get; private set; }
    public string? TriggerRef { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private Achievement() { }

    private Achievement(AchievementId id, TenantId tenantId, AchievementClientId clientId, AchievementType type)
    {
        Id = id; TenantId = tenantId; ClientId = clientId; Type = type;
    }

    public static Achievement Create(TenantId tenantId, AchievementClientId clientId, AchievementType type)
        => new(AchievementId.New(), tenantId, clientId, type);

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
        _events.Add(new AchievementUnlocked(TenantId, Id, ClientId, Type, triggerRef, now));
        return true;
    }
}
