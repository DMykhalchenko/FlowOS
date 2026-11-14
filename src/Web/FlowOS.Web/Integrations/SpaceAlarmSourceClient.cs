// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Platform.Application.Tenants;

namespace FlowOS.Web.Integrations;

/// <summary>What the sheet «Джерело сигналу» shows (boards AlarmSource, AlarmSourceDown).</summary>
/// <param name="SpaceName">The space's name, for the sheet's eyebrow «Простір Дихання · тривога».</param>
/// <param name="Region">The region the space's address reads against, or null when its city has none (the sheet then says so and offers the hand only).</param>
/// <param name="Address">The address as the person wrote it, shown under the region.</param>
/// <param name="Mode">The space's choice; a space that never chose is on the map.</param>
/// <param name="Status">Whether the platform's source answers.</param>
public sealed record SpaceAlarmSourceView(string SpaceName, AlarmRegion? Region, string? Address, SpaceAlarmSourceMode Mode, AlarmSourceStatus Status)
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
}

// Each operation resolves what it needs from a fresh child scope: the settings body shares its circuit with its siblings, and one circuit-scoped DbContext raced on is the #2453 hazard (ADR-0014).
public sealed class SpaceAlarmSourceClient(IServiceScopeFactory scopeFactory) : ISpaceAlarmSourceClient
{
    public async Task<SpaceAlarmSourceView?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var tenant = await services.GetRequiredService<ITenantRepository>().FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return null;

        var region = services.GetRequiredService<ICityReference>().TryResolveLocality(tenant.AddressLocality, out var city)
            ? AlarmRegions.OfCity(city.Slug)
            : null;
        var address = string.Join(", ", new[] { tenant.StreetAddress, tenant.AddressLocality }.Where(p => !string.IsNullOrWhiteSpace(p)));
        var mode = await services.GetRequiredService<GetSpaceAlarmSourceHandler>().HandleAsync(new GetSpaceAlarmSourceQuery(tenantId), cancellationToken).ConfigureAwait(false);

        return new SpaceAlarmSourceView(tenant.Name, region, address.Length == 0 ? null : address, mode, services.GetRequiredService<IAlarmSourceHealth>().Current);
    }

    public async Task SetModeAsync(TenantId tenantId, SpaceAlarmSourceMode mode, string actor, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetSpaceAlarmSourceHandler>()
            .HandleAsync(new SetSpaceAlarmSourceCommand(tenantId, mode, actor), cancellationToken).ConfigureAwait(false);
    }
}
