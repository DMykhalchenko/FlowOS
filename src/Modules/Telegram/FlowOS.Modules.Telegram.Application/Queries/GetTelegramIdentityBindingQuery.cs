// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.Queries;

public sealed record GetTelegramIdentityBindingQuery(TenantId TenantId, long TelegramUserId);

public sealed class GetTelegramIdentityBindingHandler
{
    private readonly ITelegramIdentityBindingRepository _repository;

    public GetTelegramIdentityBindingHandler(ITelegramIdentityBindingRepository repository)
        => _repository = repository;

    public async Task<TelegramBindingDto?> HandleAsync(
        GetTelegramIdentityBindingQuery query,
        CancellationToken cancellationToken)
    {
        if (query.TenantId == default)
            throw new InvalidOperationException("telegram.binding.tenant_required");

        var binding = await _repository.FindAsync(query.TenantId, query.TelegramUserId, cancellationToken);
        return binding is null ? null : TelegramBindingDto.From(binding);
    }
}
