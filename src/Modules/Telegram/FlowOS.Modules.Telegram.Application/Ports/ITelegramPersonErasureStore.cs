// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Telegram.Application.Ports;

// #12080 (owner, 04.12) — a deleted account keeps no Telegram binding: the platform one and every space's one go, with their Telegram ids and
// the display name Telegram gave. A separate port rather than members on the binding repositories, which a dozen test doubles implement.
public interface ITelegramPersonErasureStore
{
    // Deletes every binding of the person, active or not, in every space, and answers how many of each went. Idempotent: a second run deletes nothing.
    Task<(int Platform, int Space)> DeleteBindingsOfAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
