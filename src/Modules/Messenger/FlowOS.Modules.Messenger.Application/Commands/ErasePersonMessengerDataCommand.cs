// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Ports;

namespace FlowOS.Modules.Messenger.Application.Commands;

// #13761 — a person's account was deleted: what Meta gave about them is deleted at once, not revoked. A revoked row still holds the
// page-scoped id, a disconnected one the Instagram id and the username.
public sealed record ErasePersonMessengerDataCommand(PlatformActorId ActorId);

public sealed class ErasePersonMessengerDataHandler
{
    private readonly IMessengerPersonErasureStore _store;

    public ErasePersonMessengerDataHandler(IMessengerPersonErasureStore store) => _store = store;

    public Task<int> HandleAsync(ErasePersonMessengerDataCommand command, CancellationToken cancellationToken) =>
        _store.DeleteAllOfAsync(command.ActorId, cancellationToken);
}
