// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public interface IRewardGrantRepository
{
    Task<bool> ExistsBySourceAsync(TenantId? tenantId, GamificationSubject subject, string source, CancellationToken cancellationToken);

    // Every grant whose subject is this platform actor (Kind = PlatformActor AND Id), for the account merge (DEC-137 §4).
    Task<IReadOnlyList<RewardGrant>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #7335 — the badges a subject was given by owners' rules (RuleKind = Badge), for «Навчання»; Kind AND Id.
    Task<IReadOnlyList<RewardGrant>> GetRuleBadgesAsync(GamificationSubject subject, CancellationToken cancellationToken);

    Task AddAsync(RewardGrant grant, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
