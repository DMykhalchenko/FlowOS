// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record MarkMessengerPageHealthyCommand(TenantId TenantId, MetaPageId PageId, MessengerSurface Surface);

public sealed class MarkMessengerPageHealthyHandler
{
    private readonly IMessengerPageConnectionRepository _repository;

    public MarkMessengerPageHealthyHandler(IMessengerPageConnectionRepository repository)
        => _repository = repository;

    public async Task HandleAsync(MarkMessengerPageHealthyCommand command, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(command.TenantId, command.PageId, command.Surface, cancellationToken);
        if (connection is null)
            throw new InvalidOperationException("messenger.page_connection.not_found");

        connection.MarkHealthy(DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken);
    }
}
