// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.Queries;
namespace FlowOS.Modules.Integrations.Application.Feeds;

public sealed class GetTenantFeedTokenForActorHandler
{
    private readonly ITenantFeedTokenRepository _repository;

    public GetTenantFeedTokenForActorHandler(ITenantFeedTokenRepository repository) => _repository = repository;

    public async Task<TenantFeedTokenStatusDto> HandleAsync(GetTenantFeedTokenForActorQuery query, CancellationToken cancellationToken)
    {
        var token = await _repository.FindAsync(query.TenantId, query.Kind, cancellationToken);
        if (token is null || !token.IsActive)
            return new TenantFeedTokenStatusDto(false, null, null, null);

        return new TenantFeedTokenStatusDto(true, token.TokenValue.Value, token.IssuedAt, token.RotatedAt);
    }
}
