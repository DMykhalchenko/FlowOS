// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.BuildingBlocks.Application.Feeds;
using FlowOS.Modules.Integrations.Domain.Entities;

namespace FlowOS.Modules.Integrations.Application.Feeds;

public sealed class EnableTenantFeedTokenHandler
{
    private readonly ITenantFeedTokenRepository _repository;
    private readonly IFeedTokenGenerator _tokenGenerator;

    public EnableTenantFeedTokenHandler(ITenantFeedTokenRepository repository, IFeedTokenGenerator tokenGenerator)
    {
        _repository = repository;
        _tokenGenerator = tokenGenerator;
    }

    public async Task<TenantFeedTokenResult> HandleAsync(EnableTenantFeedTokenCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var existing = await _repository.FindAsync(command.TenantId, command.Kind, cancellationToken);

        if (existing is null)
        {
            var token = TenantFeedToken.Issue(command.TenantId, command.Kind, _tokenGenerator.Generate(), now);
            await _repository.AddAsync(token, cancellationToken);
            await _repository.SaveChangesAsync(cancellationToken);
            return new TenantFeedTokenResult(true, token.TokenValue.Value, null);
        }

        if (existing.IsActive)
            return new TenantFeedTokenResult(false, null, "tenant_feed_token.already_active");

        existing.Reactivate(_tokenGenerator.Generate(), now);
        await _repository.SaveChangesAsync(cancellationToken);
        return new TenantFeedTokenResult(true, existing.TokenValue.Value, null);
    }
}
