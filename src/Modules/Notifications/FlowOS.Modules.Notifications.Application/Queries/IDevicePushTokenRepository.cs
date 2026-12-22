// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Queries;

// Keyed by the device SESSION and by the PERSON, with no tenant anywhere (net11 3.7): a native-shell token belongs to the person's device, like PushSubscription.
public interface IDevicePushTokenRepository
{
    // One session = one token, so the session id is the natural key for an upsert (the system rotates the token under the same session).
    Task<DevicePushToken?> FindBySessionAsync(Guid deviceSessionId, CancellationToken cancellationToken);

    // The person's devices — what the sender addresses, and what account erasure removes.
    Task<IReadOnlyList<DevicePushToken>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(DevicePushToken token, CancellationToken cancellationToken);

    Task RemoveAsync(DevicePushToken token, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    // False when another writer registered the same session first (the unique index refused this one); the tracker is cleared, so the caller loads again.
    Task<bool> TrySaveRegistrationAsync(CancellationToken cancellationToken);
}
