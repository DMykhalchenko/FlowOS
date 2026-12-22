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
