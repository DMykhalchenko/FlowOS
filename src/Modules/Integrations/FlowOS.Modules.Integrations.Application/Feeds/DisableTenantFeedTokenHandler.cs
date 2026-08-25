// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.Queries;
namespace FlowOS.Modules.Integrations.Application.Feeds;

public sealed class DisableTenantFeedTokenHandler
{
    private readonly ITenantFeedTokenRepository _repository;

    public DisableTenantFeedTokenHandler(ITenantFeedTokenRepository repository) => _repository = repository;

    public async Task DisableAsync(DisableTenantFeedTokenCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.TenantId, command.Kind, cancellationToken);
        if (existing is null)
            return;

        existing.Disable(DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken);
    }
}
