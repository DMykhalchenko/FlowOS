using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Web.Admin;

public sealed record StudioSettingsDto(
    string Name,
    string? StreetAddress,
    string? AddressLocality,
    string? Telephone,
    string? GoogleBusinessProfileUrl,
    string TimeZoneId,
    bool IsGoogleSignInEnabled,
    bool IsFacebookSignInEnabled);

public interface IStudioSettingsClient
{
    Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, CancellationToken cancellationToken);
    Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken);
    Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken);
}

public sealed class StudioSettingsClient : IStudioSettingsClient
{
    private readonly ITenantRepository _repository;
    private readonly UpdateStudioSettingsHandler _updateHandler;
    private readonly SetGoogleSignInEnabledHandler _googleHandler;
    private readonly SetFacebookSignInEnabledHandler _facebookHandler;
    private readonly GetPlaceCharacteristicsHandler _getPlaceHandler;
    private readonly SetDisciplinesWelcomedHandler _setDisciplinesHandler;

    public StudioSettingsClient(
        ITenantRepository repository,
        UpdateStudioSettingsHandler updateHandler,
        SetGoogleSignInEnabledHandler googleHandler,
        SetFacebookSignInEnabledHandler facebookHandler,
        GetPlaceCharacteristicsHandler getPlaceHandler,
        SetDisciplinesWelcomedHandler setDisciplinesHandler)
    {
        _repository = repository;
        _updateHandler = updateHandler;
        _googleHandler = googleHandler;
        _facebookHandler = facebookHandler;
        _getPlaceHandler = getPlaceHandler;
        _setDisciplinesHandler = setDisciplinesHandler;
    }

    public async Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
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
            tenant.IsFacebookSignInEnabled);
    }

    public Task UpdateAsync(
        TenantId tenantId,
        string actor,
        string? streetAddress,
        string? addressLocality,
        string? telephone,
        string? googleBusinessProfileUrl,
        string timeZoneId,
        CancellationToken cancellationToken)
        => _updateHandler.HandleAsync(
            new UpdateStudioSettingsCommand(tenantId, actor, streetAddress, addressLocality, telephone, googleBusinessProfileUrl, timeZoneId),
            cancellationToken);

    public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
        => _googleHandler.HandleAsync(new SetGoogleSignInEnabledCommand(tenantId, actor, enabled), cancellationToken);

    public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
        => _facebookHandler.HandleAsync(new SetFacebookSignInEnabledCommand(tenantId, actor, enabled), cancellationToken);

    public async Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var dto = await _getPlaceHandler
            .HandleAsync(new GetPlaceCharacteristicsQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);
        return dto?.DisciplinesWelcomed ?? [];
    }

    public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
        => _setDisciplinesHandler.HandleAsync(
            new SetDisciplinesWelcomedCommand(tenantId, disciplines, actor),
            cancellationToken);
}
