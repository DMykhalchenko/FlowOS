// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Commands;

// Application-layer contract only — deliberately agnostic to HOW pageAccessToken was obtained.
// The OAuth code-exchange and encryption happen in the infrastructure adapter (#3707); this
// handler only persists the resulting aggregate state.
public sealed record ConnectMessengerPageCommand(
    TenantId TenantId,
    MetaPageId PageId,
    MessengerSurface Surface,
    string PageAccessToken,
    string? Username = null,
    string? PageName = null);

public sealed class ConnectMessengerPageHandler
{
    private readonly IMessengerPageConnectionRepository _repository;

    public ConnectMessengerPageHandler(IMessengerPageConnectionRepository repository)
        => _repository = repository;

    public async Task HandleAsync(ConnectMessengerPageCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var existing = await _repository.FindAsync(command.TenantId, command.PageId, command.Surface, cancellationToken);

        if (existing is not null)
            existing.Reconnect(command.PageAccessToken, now, command.Username, command.PageName);
        else
            await _repository.AddAsync(
                MessengerPageConnection.Connect(
                    command.TenantId, command.PageId, command.Surface, command.PageAccessToken, now, command.Username, command.PageName),
                cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);
    }
}
