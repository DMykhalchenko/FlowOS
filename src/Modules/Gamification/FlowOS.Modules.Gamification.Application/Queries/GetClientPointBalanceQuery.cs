// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record GetClientPointBalanceQuery(TenantId TenantId, AchievementClientId ClientId);

public sealed class GetClientPointBalanceQueryHandler
{
    private readonly IPointTransactionRepository _repository;
    public GetClientPointBalanceQueryHandler(IPointTransactionRepository repository) => _repository = repository;

    public async Task<PointBalanceDto> HandleAsync(GetClientPointBalanceQuery query, CancellationToken cancellationToken)
    {
        var balance = await _repository.GetBalanceAsync(query.TenantId, query.ClientId, cancellationToken).ConfigureAwait(false);
        return new PointBalanceDto(query.ClientId.Value, balance);
    }
}
