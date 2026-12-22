// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Platform.Application.DeviceSessions;

namespace FlowOS.Web.Notifications;

// net11 3.7 (#11872): which of a person's device sessions have not been revoked — the composition root reads Platform for Notifications, which may not.
public sealed class DeviceSessionLiveness(IServiceScopeFactory scopeFactory) : IDeviceSessionLiveness
{
    public async Task<IReadOnlySet<Guid>> LiveAmongAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var sessions = scope.ServiceProvider.GetRequiredService<IDeviceSessionRepository>();
        var live = new HashSet<Guid>();
        foreach (var id in sessionIds)
            if (await sessions.FindAsync(id, cancellationToken).ConfigureAwait(false) is { IsRevoked: false })
                live.Add(id);

        return live;
    }
}
