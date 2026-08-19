// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record DisconnectMessengerPageCommand(TenantId TenantId, MetaPageId PageId, MessengerSurface Surface);

public sealed class DisconnectMessengerPageHandler
{
    private readonly IMessengerPageConnectionRepository _repository;

    public DisconnectMessengerPageHandler(IMessengerPageConnectionRepository repository)
        => _repository = repository;

    public async Task HandleAsync(DisconnectMessengerPageCommand command, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(command.TenantId, command.PageId, command.Surface, cancellationToken);
        if (connection is null)
            throw new InvalidOperationException("messenger.page_connection.not_found");

        connection.Disconnect(DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken);
    }
}
