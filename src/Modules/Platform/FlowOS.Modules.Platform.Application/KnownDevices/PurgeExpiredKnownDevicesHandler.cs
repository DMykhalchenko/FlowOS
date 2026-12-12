// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.KnownDevices;

// DEC-337 item 5 — a record is deleted 90 days after last_seen. A sweep enforces it; without one «90 days» would be a sentence.
public sealed class PurgeExpiredKnownDevicesHandler(IKnownDeviceRepository repository)
{
    public Task<int> HandleAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => repository.DeleteLastSeenAtOrBeforeAsync(now - KnownDevice.Retention, cancellationToken);
}
