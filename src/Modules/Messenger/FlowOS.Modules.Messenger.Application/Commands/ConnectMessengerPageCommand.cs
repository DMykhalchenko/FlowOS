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
    string? PageName = null,
    MetaTokenGrant TokenGrant = MetaTokenGrant.User);

public sealed class ConnectMessengerPageHandler
{
    private readonly IMessengerPageConnectionRepository _repository;
    private readonly TimeProvider _clock;

    public ConnectMessengerPageHandler(IMessengerPageConnectionRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(ConnectMessengerPageCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        // Meta v2 L2 (#10243) — a space has one live Page per surface: connecting another Page («Обрати іншу сторінку») retires the one before
        // it, so delivery never has two live connections to choose between (FindConnectedByTenantAsync returns one).
        foreach (var live in await _repository.ListLiveByTenantAsync(command.TenantId, command.Surface, cancellationToken))
        {
            if (live.PageId != command.PageId)
                live.Disconnect(now);
        }

        var existing = await _repository.FindAsync(command.TenantId, command.PageId, command.Surface, cancellationToken);

        if (existing is not null)
            existing.Reconnect(command.PageAccessToken, now, command.Username, command.PageName, command.TokenGrant);
        else
            await _repository.AddAsync(
                MessengerPageConnection.Connect(
                    command.TenantId, command.PageId, command.Surface, command.PageAccessToken, now, command.Username, command.PageName,
                    command.TokenGrant),
                cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);
    }
}
