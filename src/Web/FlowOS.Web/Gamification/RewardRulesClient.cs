// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Gamification;

public interface IRewardRulesClient
{
    // The owner's own rules, active and deactivated: the owner is part of the question (#7397), never a filter applied after.
    Task<IReadOnlyList<RewardRuleDto>> GetRulesAsync(RewardOwner owner, CancellationToken cancellationToken);
}

// Each operation resolves its handler from a fresh child scope, so a page and its children never share the circuit's
// DbContext (ADR-0014).
public sealed class RewardRulesClient : IRewardRulesClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public RewardRulesClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<RewardRuleDto>> GetRulesAsync(RewardOwner owner, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOwnerRewardRulesQueryHandler>();
        return await handler.HandleAsync(new GetOwnerRewardRulesQuery(owner, IncludeInactive: true), cancellationToken).ConfigureAwait(false);
    }
}
