// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Studios;

internal sealed record PremisesChoice(PremisesKind Kind, OperatingMode Mode);

// Slug is null for the doors that let the system derive the address from the name (the onboarding form);
// a wizard that shows the address page to the person passes the one it showed.
internal sealed record HostProvisioningRequest(
    string StudioName,
    string DisplayName,
    string Email,
    string? Slug = null,
    string? StreetAddress = null,
    string? City = null,
    PremisesChoice? Premises = null,
    IReadOnlyList<string>? Disciplines = null,
    string? SpaceName = null,
    int? SpaceCapacity = null);

internal enum HostProvisioningOutcome
{
    Provisioned,
    AlreadyHasTenant,
    SlugTaken,
    Invalid,
}

// TenantId and FirstHallId are set when the outcome is Provisioned: the caller that saves more (the premises wizard's terms) needs both.
internal sealed record HostProvisioningResult(
    HostProvisioningOutcome Outcome, string? Code = null, TenantId? TenantId = null, HallId? FirstHallId = null);

// THE ONE DOOR A PERSON WITHOUT A STUDIO BECOMES ITS HOST THROUGH (#8552, owner 2026-10-26).
//
// `/account/complete-host-onboarding` and the premises wizard's «Створити» are the same act — a tenant, the Host
// role, the studio-name claim — so they go through the same command instead of two copies that
// drift. Registration's own door (`HandleCreateStudio`) keeps calling `ProvisionStudioForUserAsync` directly: it
// asks the person for nothing and derives everything. Reissuing the auth cookie so the new claims take effect needs the HTTP response, so it stays
// with the caller that has one.
//
// Everything the domain can refuse is asked BEFORE the first write (DEC-376): a refusal leaves no tenant, no role,
// no claim. After the first write a failure of a later optional part (the address, the disciplines, the profile)
// leaves what was made without that part — a legal state, never an undo.
internal sealed class HostProvisioning
{
    private readonly UserManager<FlowOSUser> _users;
    private readonly RoleManager<FlowOSRole> _roles;
    private readonly ITenantRepository _tenants;
    private readonly CreateHallHandler _halls;
    private readonly SetDisciplinesWelcomedHandler _disciplines;
    private readonly UpdateStudioSettingsHandler _settings;
    private readonly SetPremisesProfileHandler _premises;

    public HostProvisioning(
        UserManager<FlowOSUser> users,
        RoleManager<FlowOSRole> roles,
        ITenantRepository tenants,
        CreateHallHandler halls,
        SetDisciplinesWelcomedHandler disciplines,
        UpdateStudioSettingsHandler settings,
        SetPremisesProfileHandler premises)
    {
        _users = users;
        _roles = roles;
        _tenants = tenants;
        _halls = halls;
        _disciplines = disciplines;
        _settings = settings;
        _premises = premises;
    }

    public async Task<HostProvisioningResult> ProvisionAsync(
        FlowOSUser user,
        HostProvisioningRequest request,
        CancellationToken cancellationToken)
    {
        if (user.TenantId is not null)
            return new HostProvisioningResult(HostProvisioningOutcome.AlreadyHasTenant);

        if (string.IsNullOrWhiteSpace(request.StudioName))
            return Invalid("tenant.name_required");

        if (request.Premises is { } premises
            && (!Enum.IsDefined(premises.Kind) || !Enum.IsDefined(premises.Mode)))
        {
            return Invalid("tenant.premises_kind_invalid");
        }

        string? slug = null;
        if (request.Slug is not null)
        {
            slug = request.Slug.Trim().ToLowerInvariant();
            if (slug.Length == 0)
                return Invalid("tenant.slug_required");

            if (await _tenants.FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false) is not null)
                return new HostProvisioningResult(HostProvisioningOutcome.SlugTaken, "tenant.slug_taken");
        }

        var firstHall = await AccountEndpoints.ProvisionStudioForUserAsync(
            user, request.DisplayName, request.StudioName, request.Email, _users, _roles, _tenants, _halls,
            cancellationToken, request.SpaceName, request.SpaceCapacity, slug).ConfigureAwait(false);

        var tenantId = user.TenantId!.Value;

        if (request.Premises is { } choice)
            await _premises.HandleAsync(new SetPremisesProfileCommand(tenantId, choice.Kind, choice.Mode), cancellationToken).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(request.StreetAddress) || !string.IsNullOrWhiteSpace(request.City))
        {
            await _settings.HandleAsync(
                new UpdateStudioSettingsCommand(
                    tenantId,
                    request.DisplayName,
                    request.StreetAddress,
                    request.City,
                    Telephone: null,
                    GoogleBusinessProfileUrl: null,
                    // #5507 — the platform default, not a literal: the tenant has just been through `Tenant.Create`,
                    // so this call must not overwrite whatever that default now is.
                    TimeZoneId: Tenant.DefaultTimeZoneId,
                    // Free text only; coordinates are captured where a Places suggestion is offered (Studio Settings, #3519).
                    Coordinates: null),
                cancellationToken).ConfigureAwait(false);
        }

        if (request.Disciplines is { Count: > 0 })
        {
            await _disciplines.HandleAsync(
                new SetDisciplinesWelcomedCommand(tenantId, request.Disciplines, request.DisplayName),
                cancellationToken).ConfigureAwait(false);
        }

        return new HostProvisioningResult(HostProvisioningOutcome.Provisioned, null, tenantId, firstHall);
    }

    private static HostProvisioningResult Invalid(string code) => new(HostProvisioningOutcome.Invalid, code);
}
