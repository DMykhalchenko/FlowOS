using FlowOS.BuildingBlocks.Domain.Tenancy;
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
}

public sealed class StudioSettingsClient : IStudioSettingsClient
{
    private readonly ITenantRepository _repository;
    private readonly UpdateStudioSettingsHandler _updateHandler;

    public StudioSettingsClient(ITenantRepository repository, UpdateStudioSettingsHandler updateHandler)
    {
        _repository = repository;
        _updateHandler = updateHandler;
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
}
