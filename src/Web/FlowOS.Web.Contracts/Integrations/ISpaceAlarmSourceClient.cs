// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Platform.Application.Tenants;

namespace FlowOS.Web.Integrations;

/// <summary>What the sheet «Джерело сигналу» shows (boards AlarmSource, AlarmSourceDown).</summary>
/// <param name="SpaceName">The space's name, for the sheet's eyebrow «Простір Дихання · тривога».</param>
/// <param name="Region">The region the space's address reads against, or null when its city has none (the sheet then says so and offers the hand only).</param>
/// <param name="Address">The address as the person wrote it, shown under the region.</param>
/// <param name="Mode">The space's choice; a space that never chose is on the map.</param>
/// <param name="Status">Whether the platform's source answers.</param>
/// <param name="Manual">The alarm the owner or an administrator announced by hand and has not ended, or null.</param>
public sealed record SpaceAlarmSourceView(string SpaceName, AlarmRegion? Region, string? Address, SpaceAlarmSourceMode Mode, AlarmSourceStatus Status, ManualAlarmView? Manual = null)
{
    /// <summary>Whether the map can serve this space at all: only a space whose city has a region on the provider's map.</summary>
    public bool MapAvailable => Region is not null;

    /// <summary>What the space is effectively on: the map needs a region, so a space on «Map» with no region is, in fact, by hand.</summary>
    public SpaceAlarmSourceMode EffectiveMode => Mode == SpaceAlarmSourceMode.Map && MapAvailable ? SpaceAlarmSourceMode.Map : SpaceAlarmSourceMode.Manual;
}

public interface ISpaceAlarmSourceClient
{
    Task<SpaceAlarmSourceView?> GetAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task SetModeAsync(TenantId tenantId, SpaceAlarmSourceMode mode, string actor, CancellationToken cancellationToken);

    /// <summary>«Оголосити тривогу» (<paramref name="active"/>) / «Відбій» by hand. The caller has checked that the person is the owner or an administrator of the space; the name shown on the sheet is the person's own profile name.</summary>
    Task AnnounceAsync(TenantId tenantId, bool active, PlatformActorId? actorId, CancellationToken cancellationToken);

    /// <summary>«Завершити тривогу» on the item «відбій не надійшов» (boards ActualAlarmUnended): the host ends the alarm of the space. False when the person is not one who may act for that space.</summary>
    Task<bool> EndAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);
}
