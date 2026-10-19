using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// In-memory stand-ins that behave like the real repositories where it matters for the rules: every owner and subject match is on
// Kind AND Id, never on the Guid alone (ADR-0019).
internal sealed class InMemoryRewardGrantRepository : IRewardGrantRepository
{
    public readonly List<RewardGrant> Store = [];

    public Task<bool> ExistsBySourceAsync(TenantId? t, GamificationSubject s, string source, CancellationToken ct)
        => Task.FromResult(Store.Any(g => g.TenantId == t && g.Subject == s && g.Source == source));

    public Task<IReadOnlyList<RewardGrant>> GetBySourcePrefixesAsync(TenantId? t, GamificationSubject s, IReadOnlyList<string> prefixes, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RewardGrant>>(
            Store.Where(g => g.TenantId == t && g.Subject == s && prefixes.Any(p => g.Source.StartsWith(p, StringComparison.Ordinal))).ToList());

    public Task<IReadOnlyList<RewardGrant>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RewardGrant>>(Store.Where(g => g.Subject == GamificationSubject.OfActor(actorId)).ToList());

    public Task AddAsync(RewardGrant g, CancellationToken ct) { Store.Add(g); return Task.CompletedTask; }

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class InMemoryRewardRuleRepository : IRewardRuleRepository
{
    public readonly List<RewardRule> Store = [];

    public Task<RewardRule?> FindAsync(RewardOwner owner, RewardRuleId ruleId, CancellationToken ct)
        => Task.FromResult(Store.FirstOrDefault(r => r.Owner == owner && r.Id == ruleId));

    public Task<IReadOnlyList<RewardRule>> GetByOwnerAsync(RewardOwner owner, bool includeInactive, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RewardRule>>(
            Store.Where(r => r.Owner == owner && (includeInactive || r.IsActive)).OrderByDescending(r => r.CreatedAt).ToList());

    public Task<IReadOnlyList<RewardRule>> GetForTriggerAsync(RewardOwner owner, RewardTrigger trigger, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RewardRule>>(Store.Where(r => r.Owner == owner && r.Trigger == trigger).ToList());

    public Task<IReadOnlyList<RewardRule>> GetOwnedByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RewardRule>>(Store.Where(r => r.Owner == RewardOwner.Practitioner(actorId)).ToList());

    public Task AddAsync(RewardRule rule, CancellationToken ct) { Store.Add(rule); return Task.CompletedTask; }

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}
