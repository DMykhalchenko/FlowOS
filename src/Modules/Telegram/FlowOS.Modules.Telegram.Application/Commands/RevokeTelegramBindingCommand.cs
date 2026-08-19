// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Queries;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record RevokeTelegramBindingCommand(TenantId TenantId, long TelegramUserId, string Reason);

public sealed class RevokeTelegramBindingHandler
{
    private readonly ITelegramIdentityBindingRepository _repository;

    public RevokeTelegramBindingHandler(ITelegramIdentityBindingRepository repository)
        => _repository = repository;

    public async Task HandleAsync(RevokeTelegramBindingCommand command, CancellationToken cancellationToken)
    {
        var binding = await _repository.FindAsync(command.TenantId, command.TelegramUserId, cancellationToken);
        if (binding is null)
            throw new InvalidOperationException("telegram.binding.not_found");

        binding.Revoke(command.Reason);
        await _repository.SaveChangesAsync(cancellationToken);
    }
}
