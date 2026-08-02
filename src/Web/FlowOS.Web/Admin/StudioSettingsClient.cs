using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Admin;

public sealed record StudioSettingsDto(
    string Name,
    string? StreetAddress,
    string? AddressLocality,
    string? Telephone,
    string? GoogleBusinessProfileUrl,
    string TimeZoneId,
    bool IsGoogleSignInEnabled,
    bool IsFacebookSignInEnabled,
    // Read-side projection only — a caller that omits these is saying "coordinates are not what this
    // is about", which is the normal case for a tenant whose address was typed as free text (#3519).
    double? Latitude = null,
    double? Longitude = null);

public interface IStudioSettingsClient
{
    Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, double? latitude, double? longitude, CancellationToken cancellationToken);
    Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken);
    Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken);
    // The studio's public slug — the first segment of every public URL it owns (#2510). Read through this
    // already scope-isolated client rather than by injecting ITenantRepository into a feed source, which
    // would put a circuit-lifetime repository back on the drum's own circuit (ADR-0014).
    Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken);
}

// Each operation resolves its handlers/repository from a fresh DI child scope instead of
// constructor-injecting them, so overlapping calls from a page and its children never share
// (and race on) the one circuit-scoped DbContext — the hazard behind #2453. See ADR-0014.
public sealed class StudioSettingsClient : IStudioSettingsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public StudioSettingsClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var tenant = await repository.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return null;

        return new StudioSettingsDto(
            tenant.Name,
            tenant.StreetAddress,
            tenant.AddressLocality,
            tenant.Telephone,
            tenant.GoogleBusinessProfileUrl,
            tenant.TimeZoneId,
            tenant.IsGoogleSignInEnabled,
            tenant.IsFacebookSignInEnabled,
            tenant.Coordinates?.Latitude,
            tenant.Coordinates?.Longitude);
    }

    public async Task UpdateAsync(
        TenantId tenantId,
        string actor,
        string? streetAddress,
        string? addressLocality,
        string? telephone,
        string? googleBusinessProfileUrl,
        string timeZoneId,
        double? latitude,
        double? longitude,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UpdateStudioSettingsHandler>();
        await handler.HandleAsync(
            new UpdateStudioSettingsCommand(
                tenantId, actor, streetAddress, addressLocality, telephone, googleBusinessProfileUrl, timeZoneId,
                // The two halves arrive separately from JS interop; this is the one place they become a
                // pair, and the only place a half-pair can still be rejected (`geo.incomplete_pair`).
                GeoCoordinates.CreateOptional(latitude, longitude)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetGoogleSignInEnabledHandler>();
        await handler.HandleAsync(new SetGoogleSignInEnabledCommand(tenantId, actor, enabled), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetFacebookSignInEnabledHandler>();
        await handler.HandleAsync(new SetFacebookSignInEnabledCommand(tenantId, actor, enabled), cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var tenant = await repository.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return tenant?.Slug;
    }

    public async Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPlaceCharacteristicsHandler>();
        var dto = await handler
            .HandleAsync(new GetPlaceCharacteristicsQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);
        return dto?.DisciplinesWelcomed ?? [];
    }

    public async Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetDisciplinesWelcomedHandler>();
        await handler.HandleAsync(
            new SetDisciplinesWelcomedCommand(tenantId, disciplines, actor),
            cancellationToken).ConfigureAwait(false);
    }
}
