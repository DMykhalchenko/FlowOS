// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Gamification;

// Each operation resolves its handler from a fresh child scope, so a page and its children never share the circuit's
// DbContext (ADR-0014).
public sealed class RewardRulesClient : IRewardRulesClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public RewardRulesClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    private async Task<TResult> InScopeAsync<THandler, TResult>(Func<THandler, Task<TResult>> run)
        where THandler : notnull
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<THandler>()).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<RewardRuleDto>> GetRulesAsync(RewardOwner owner, CancellationToken cancellationToken)
        => InScopeAsync<GetOwnerRewardRulesQueryHandler, IReadOnlyList<RewardRuleDto>>(
            h => h.HandleAsync(new GetOwnerRewardRulesQuery(owner, IncludeInactive: true), cancellationToken));

    public Task<int> CountIssuedAsync(RewardOwner owner, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => InScopeAsync<CountOwnerRewardsIssuedQueryHandler, int>(
            h => h.HandleAsync(new CountOwnerRewardsIssuedQuery(owner, from, to), cancellationToken));

    public Task CreateAsync(RewardOwner owner, RewardTrigger trigger, int threshold, RewardKind kind, int value, BadgeSpec? badge, CancellationToken cancellationToken)
        => InScopeAsync<CreateRewardRuleHandler, RewardRuleId>(
            h => h.HandleAsync(new CreateRewardRuleCommand(owner, trigger, threshold, kind, value, badge), cancellationToken));

    public Task UpdateAsync(RewardOwner owner, Guid ruleId, int threshold, int value, BadgeSpec? badge, CancellationToken cancellationToken)
        => InScopeAsync<UpdateRewardRuleHandler, bool>(async h =>
        {
            await h.HandleAsync(new UpdateRewardRuleCommand(owner, new RewardRuleId(ruleId), threshold, value, badge), cancellationToken).ConfigureAwait(false);
            return true;
        });

    public Task DeactivateAsync(RewardOwner owner, Guid ruleId, CancellationToken cancellationToken)
        => InScopeAsync<DeactivateRewardRuleHandler, bool>(async h =>
        {
            await h.HandleAsync(new DeactivateRewardRuleCommand(owner, new RewardRuleId(ruleId)), cancellationToken).ConfigureAwait(false);
            return true;
        });
}
