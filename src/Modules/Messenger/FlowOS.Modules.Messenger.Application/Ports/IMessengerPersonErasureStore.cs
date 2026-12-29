// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Messenger.Application.Ports;

// #13761 — a deleted account keeps nothing that Meta gave about the person: the Messenger bindings (the platform's and every space's), the
// unused link codes and the confirmed Instagram account. A separate port rather than members on four repositories and their doubles.
public interface IMessengerPersonErasureStore
{
    // Deletes every row of the person, live or not, in every space, and answers how many went. Idempotent: a second run deletes nothing.
    Task<int> DeleteAllOfAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
