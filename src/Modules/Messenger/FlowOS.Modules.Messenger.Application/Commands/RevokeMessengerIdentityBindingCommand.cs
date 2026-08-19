// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record RevokeMessengerIdentityBindingCommand(
    TenantId TenantId,
    PlatformActorId ActorId,
    MetaPageId PageId,
    MessengerSurface Surface,
    string Reason);

public sealed class RevokeMessengerIdentityBindingHandler
{
    private readonly IMessengerIdentityBindingRepository _repository;

    public RevokeMessengerIdentityBindingHandler(IMessengerIdentityBindingRepository repository)
        => _repository = repository;

    public async Task HandleAsync(RevokeMessengerIdentityBindingCommand command, CancellationToken cancellationToken)
    {
        var binding = await _repository.FindActiveByActorIdAsync(
            command.TenantId, command.ActorId, command.PageId, command.Surface, cancellationToken);

        if (binding is null)
            throw new InvalidOperationException("messenger.binding.not_found");

        binding.Revoke(command.Reason);
        await _repository.SaveChangesAsync(cancellationToken);
    }
}
