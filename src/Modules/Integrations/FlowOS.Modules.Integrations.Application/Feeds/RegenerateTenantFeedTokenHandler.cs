// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.BuildingBlocks.Application.Feeds;

namespace FlowOS.Modules.Integrations.Application.Feeds;

public sealed class RegenerateTenantFeedTokenHandler
{
    private readonly ITenantFeedTokenRepository _repository;
    private readonly IFeedTokenGenerator _tokenGenerator;

    public RegenerateTenantFeedTokenHandler(ITenantFeedTokenRepository repository, IFeedTokenGenerator tokenGenerator)
    {
        _repository = repository;
        _tokenGenerator = tokenGenerator;
    }

    public async Task<TenantFeedTokenResult> HandleAsync(RegenerateTenantFeedTokenCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.TenantId, command.Kind, cancellationToken);
        if (existing is null || !existing.IsActive)
            return new TenantFeedTokenResult(false, null, "tenant_feed_token.cannot_rotate_disabled");

        existing.Rotate(_tokenGenerator.Generate(), DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken);
        return new TenantFeedTokenResult(true, existing.TokenValue.Value, null);
    }
}
