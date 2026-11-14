// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Scheduling;

public interface ISpaceAlarmNearClient
{
    /// <summary>The region part of the yellow line («Київської області») for each of these spaces whose oblast reads yellow or partial; a space without one is absent.</summary>
    Task<IReadOnlyDictionary<Guid, string>> ReadAsync(IReadOnlyCollection<Guid> spaces, CancellationToken cancellationToken);
}

/// <summary>
/// #10378 — which of the spaces on a page have something nearby in an alarm. A space is on the line when its region reads yellow or partial on the map, the space did not choose «Лише вручну»
/// (the map is then not its own), and its region is NOT red (a red region is an alarm, the class card speaks, not this line). A failing read is no line, never a page that does not open.
/// Resolved per operation from a child scope (ADR-0014).
/// </summary>
public sealed class SpaceAlarmNearClient(IServiceScopeFactory scopes, ILogger<SpaceAlarmNearClient> logger) : ISpaceAlarmNearClient
{
    public async Task<IReadOnlyDictionary<Guid, string>> ReadAsync(IReadOnlyCollection<Guid> spaces, CancellationToken cancellationToken)
    {
        if (spaces.Count == 0)
            return new Dictionary<Guid, string>();

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            if (!services.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.IntegrationsAirAlarmSource))
                return new Dictionary<Guid, string>();

            var state = await services.GetRequiredService<IAlarmStateReader>()
                .ReadAsync(services.GetRequiredService<IOptions<AirAlarmOptions>>().Value.ActiveSource, cancellationToken).ConfigureAwait(false);
            if (state.YellowRegions.Count == 0)
                return new Dictionary<Guid, string>();

            var manual = await services.GetRequiredService<ISpaceAlarmSourceRepository>().ListManualAsync(cancellationToken).ConfigureAwait(false);
            var tenants = services.GetRequiredService<ITenantRepository>();
            var cities = services.GetRequiredService<ICityReference>();

            var result = new Dictionary<Guid, string>();
            foreach (var id in spaces)
            {
                var tenantId = new TenantId(id);
                if (manual.Contains(tenantId) || await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false) is not { } tenant)
                    continue;

                if (cities.TryResolveLocality(tenant.AddressLocality, out var city)
                    && AlarmRegions.OfCity(city.Slug) is { } region
                    && region.Uids.Any(state.YellowRegions.Contains)
                    && !region.Uids.Any(state.RedRegions.Contains))
                {
                    result[id] = region.Genitive;
                }
            }

            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The yellow alarm line could not be read; the page opens without it.");
            return new Dictionary<Guid, string>();
        }
    }
}
