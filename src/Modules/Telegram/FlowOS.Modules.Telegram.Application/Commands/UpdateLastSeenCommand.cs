// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Queries;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record UpdateLastSeenCommand(TenantId TenantId, long TelegramUserId);

public sealed class UpdateLastSeenHandler
{
    private readonly ITelegramIdentityBindingRepository _repository;

    public UpdateLastSeenHandler(ITelegramIdentityBindingRepository repository)
        => _repository = repository;

    public async Task HandleAsync(UpdateLastSeenCommand command, CancellationToken cancellationToken)
    {
        var binding = await _repository.FindAsync(command.TenantId, command.TelegramUserId, cancellationToken);
        if (binding is null)
            return;

        binding.UpdateLastSeen();
        await _repository.SaveChangesAsync(cancellationToken);
    }
}
