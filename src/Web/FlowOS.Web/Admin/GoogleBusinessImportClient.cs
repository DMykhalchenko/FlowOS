// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.GoogleBusinessProfile;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Admin;

// #10258 (G4, boards IntegrationsGoogleBusiness*, SpaceEditSocialGoogle) — what the connected Google Business Profile offers the
// space page, and the writes that follow the owner's confirmation. The space has no opening-hours or website field, so only
// name, address and phone are offered (owner question open in PR #10346).
public sealed record GoogleBusinessImportPreview(string Name, string? Address, string? Locality, string? Telephone);

public sealed record GoogleBusinessImportSelection(bool Name, bool Address, bool Telephone)
{
    public bool Any => Name || Address || Telephone;
}

public interface IGoogleBusinessImportClient
{
    // Whether the space has a connected Business Profile — a database read only, never a call to Google, so the space page may ask on every open.
    Task<bool> IsConnectedAsync(TenantId tenantId, CancellationToken cancellationToken);

    // The profile as Google has it; null when the connected account manages no profile. Throws when Google refuses (zero quota until
    // the access request is approved, a revoked token) — the caller shows the failure, it never invents an empty profile.
    Task<GoogleBusinessImportPreview?> GetPreviewAsync(TenantId tenantId, CancellationToken cancellationToken);

    // Writes only the selected fields to the space page; everything else is untouched.
    Task ApplyAsync(TenantId tenantId, string actor, GoogleBusinessImportSelection selection, CancellationToken cancellationToken);

    // Points the profile's booking link at the space's public page. False when the account manages no profile.
    Task<bool> SetBookingLinkAsync(TenantId tenantId, string requestBaseUri, CancellationToken cancellationToken);
}

// Each operation resolves what it needs from a fresh DI child scope (ADR-0014) — the settings body and the contacts sheet may
// call it while other components use the circuit's own context.
public sealed class GoogleBusinessImportClient : IGoogleBusinessImportClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IStudioSettingsClient _studio;
    private readonly IPublicOrigin _origin;

    public GoogleBusinessImportClient(IServiceScopeFactory scopeFactory, IStudioSettingsClient studio, IPublicOrigin origin)
    {
        _scopeFactory = scopeFactory;
        _studio = studio;
        _origin = origin;
    }

    public async Task<bool> IsConnectedAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IExternalAccountRepository>();
        var account = await accounts.FindConnectedAsync(tenantId, ExternalProvider.Google, ExternalCapability.BusinessProfile, cancellationToken).ConfigureAwait(false);
        return account is not null;
    }

    public async Task<GoogleBusinessImportPreview?> GetPreviewAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<GoogleBusinessProfileService>();
        var location = await service.GetProfileAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return location is null
            ? null
            : new GoogleBusinessImportPreview(location.Title, location.StreetAddress, location.Locality, location.Telephone);
    }

    public async Task ApplyAsync(TenantId tenantId, string actor, GoogleBusinessImportSelection selection, CancellationToken cancellationToken)
    {
        if (!selection.Any)
            return;

        var preview = await GetPreviewAsync(tenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("integration.google_business_no_profile");

        if (selection.Name && !string.IsNullOrWhiteSpace(preview.Name))
            await _studio.RenameAsync(tenantId, preview.Name, cancellationToken).ConfigureAwait(false);

        if (selection.Address && !string.IsNullOrWhiteSpace(preview.Address))
        {
            // The pin and the note described the old address; a stale pin on a new street is worse than none, so both are cleared.
            await _studio.ChangeAddressAsync(tenantId, actor, preview.Address, preview.Locality, null, null, null, cancellationToken).ConfigureAwait(false);
        }

        if (selection.Telephone && !string.IsNullOrWhiteSpace(preview.Telephone))
        {
            var current = await _studio.GetAsync(tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("tenant.not_found");
            await _studio.UpdateAsync(
                tenantId, actor, current.StreetAddress, current.AddressLocality, preview.Telephone, current.GoogleBusinessProfileUrl,
                current.TimeZoneId, current.Latitude, current.Longitude, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<bool> SetBookingLinkAsync(TenantId tenantId, string requestBaseUri, CancellationToken cancellationToken)
    {
        var slug = await _studio.GetSlugAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(slug))
            return false;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<GoogleBusinessProfileService>();
        return await service.SetBookingLinkAsync(tenantId, new Uri(EntryPointLinks.SpaceLink(_origin.Origin(requestBaseUri), slug, EntryPointLinks.Maps)), cancellationToken).ConfigureAwait(false);
    }
}
