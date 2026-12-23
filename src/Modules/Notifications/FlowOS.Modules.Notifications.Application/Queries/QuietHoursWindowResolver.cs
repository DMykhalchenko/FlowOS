// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// The window that holds a person's Normal and Low notifications, and the kinds they let through it — one chain for everything that asks (#2861/#6507, DEC-267, #10483).
// The person's OWN setting wins whenever they have one, and inheritance is keyed on ROW EXISTENCE, not on the window: a row turned OFF means «no quiet hours for me», which
// neither the studio's default nor the platform floor may re-impose. Without a row the studio's default applies, and without that the platform floor.
public sealed class QuietHoursWindowResolver
{
    private readonly IQuietHoursRepository _quietHours;
    private readonly ITenantNotificationDefaultsRepository _tenantDefaults;

    public QuietHoursWindowResolver(IQuietHoursRepository quietHours, ITenantNotificationDefaultsRepository tenantDefaults)
    {
        _quietHours = quietHours;
        _tenantDefaults = tenantDefaults;
    }

    public async Task<(QuietHoursWindow? Window, QuietHoursPassThrough PassThrough)> ResolveAsync(
        PlatformActorId actorId, TenantId? tenantId, CancellationToken cancellationToken)
    {
        var quietHours = await _quietHours.FindAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (quietHours is not null)
            return (quietHours.ActiveWindow, quietHours.PassThrough);

        var tenantDefaults = tenantId is { } tenant
            ? await _tenantDefaults.FindAsync(tenant, cancellationToken).ConfigureAwait(false)
            : null;
        return (tenantDefaults?.DefaultQuietHoursWindow ?? PlatformQuietHoursDefault.Window, QuietHoursPassThrough.None);
    }
}
