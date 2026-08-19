// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Commands;

// Invoked by the infrastructure adapter (#3707) on a persistent 401/429/503 from the Meta
// Graph API — the adapter classifies the failure, this handler only records the transition.
public sealed record MarkMessengerPageDegradedCommand(
    TenantId TenantId, MetaPageId PageId, MessengerSurface Surface, string Reason);

public sealed class MarkMessengerPageDegradedHandler
{
    private readonly IMessengerPageConnectionRepository _repository;

    public MarkMessengerPageDegradedHandler(IMessengerPageConnectionRepository repository)
        => _repository = repository;

    public async Task HandleAsync(MarkMessengerPageDegradedCommand command, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(command.TenantId, command.PageId, command.Surface, cancellationToken);
        if (connection is null)
            throw new InvalidOperationException("messenger.page_connection.not_found");

        connection.MarkDegraded(command.Reason, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken);
    }
}
