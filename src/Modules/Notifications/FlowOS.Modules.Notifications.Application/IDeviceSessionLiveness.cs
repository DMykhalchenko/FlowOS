// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application;

// Notifications may not reference Platform, which owns the device sessions. A token is removed when its session ends, but that removal is asynchronous (the outbox),
// so the sender asks the host which of the sessions it is about to send to are still live and sends to those only.
public interface IDeviceSessionLiveness
{
    Task<IReadOnlySet<Guid>> LiveAmongAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken cancellationToken);
}
