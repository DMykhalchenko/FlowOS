// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;

namespace FlowOS.Web.Scheduling;

// What the space decided for an air alarm (D16-S4 «Під час тривоги», DEC-359), as the host's banner needs it: the outcome by NAME and the shelter as minutes on foot.
public sealed record SpaceAlarmFacts(string? Outcome, int? ShelterMinutes, string? Address = null);

public interface ISpaceAlarmClient
{
    Task<SpaceAlarmFacts> GetAsync(TenantId tenantId, CancellationToken cancellationToken);
}

// Resolved per operation from a child scope (ADR-0014): the feed page calls it beside its own reads. A place that declared nothing, or a failing read, is «no facts» — never a feed
// that does not open.
public sealed class SpaceAlarmClient : ISpaceAlarmClient
{
    private readonly IServiceScopeFactory _scopes;

    public SpaceAlarmClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<SpaceAlarmFacts> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var conditions = await scope.ServiceProvider.GetRequiredService<GetPlaceConditionsHandler>()
                .HandleAsync(new GetPlaceConditionsQuery(tenantId, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName), cancellationToken)
                .ConfigureAwait(false);
            var shelter = conditions.Badges.FirstOrDefault(b => b.ShelterOutcome is not null || b.ShelterMinutes is not null);
            var settings = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Admin.IStudioSettingsClient>().GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
            var address = string.Join(", ", new[] { settings?.StreetAddress, settings?.AddressLocality }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
            return new SpaceAlarmFacts(shelter?.ShelterOutcome, shelter?.ShelterMinutes, address.Length > 0 ? address : null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new SpaceAlarmFacts(null, null);
        }
    }
}
