// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;

namespace FlowOS.Modules.Notifications.Infrastructure;

// The gateway until the owner creates FCM and APNs credentials (В5/В6): it is not configured, so the sender sends nothing and keeps every token.
public sealed class NullDevicePushGateway : IDevicePushGateway
{
    public bool IsConfigured => false;

    public Task<DevicePushOutcome> SendAsync(DevicePushTarget target, DevicePushPayload payload, CancellationToken cancellationToken) =>
        Task.FromResult(DevicePushOutcome.Retry);
}
