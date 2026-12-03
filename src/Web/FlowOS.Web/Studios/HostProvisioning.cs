// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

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
    int? SpaceCapacity = null,
    IReadOnlyList<PlaceAmenityDto>? Amenities = null,
    IReadOnlyList<OwnAmenityDto>? OwnAmenities = null,
    IReadOnlyList<PlaceNearbyItemDto>? Nearby = null,
    string? PowerOutageQueue = null,
    IReadOnlyList<string>? UnderNameKeys = null);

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
// Atomic (owner 2026-10-26, 1б): the tenant, the Host role and claim, kind and mode, the address, the disciplines and the
// conditions with the shelter are written in ONE transaction of the Platform store (the identity tables, the tenant and the place
// share it), so a failure of any of them leaves nothing — in particular never a person who holds a tenant id with no tenant and no Host
// role, which `AlreadyHasTenant` would then answer forever. The first hall is the Scheduling store's: it is laid inside the same
// call and, were the Platform commit to fail after it, would stay as a hall of a tenant that does not exist (harmless, unreferenced).
// What the caller can know before any write — a blank name, an undefined kind or mode, a taken address — is refused first.
internal sealed class HostProvisioning
{
    private readonly UserManager<FlowOSUser> _users;
    private readonly RoleManager<FlowOSRole> _roles;
    private readonly ITenantRepository _tenants;
    private readonly CreateHallHandler _halls;
    private readonly SetDisciplinesWelcomedHandler _disciplines;
    private readonly UpdateStudioSettingsHandler _settings;
    private readonly SetPremisesProfileHandler _premises;
    private readonly SetPlaceAmenitiesHandler _amenities;
    private readonly SetPlaceNearbyHandler _nearby;
    private readonly SetPlacePowerOutageQueueHandler _powerQueue;
    private readonly SetPlaceUnderNameLineHandler _underName;
    private readonly PlatformDbContext _db;
    private readonly FlowOS.Web.Conversations.FounderWelcome _welcome;

    public HostProvisioning(
        UserManager<FlowOSUser> users,
        RoleManager<FlowOSRole> roles,
        ITenantRepository tenants,
        CreateHallHandler halls,
        SetDisciplinesWelcomedHandler disciplines,
        UpdateStudioSettingsHandler settings,
        SetPremisesProfileHandler premises,
        SetPlaceAmenitiesHandler amenities,
        SetPlaceNearbyHandler nearby,
        SetPlacePowerOutageQueueHandler powerQueue,
        SetPlaceUnderNameLineHandler underName,
        PlatformDbContext db,
        FlowOS.Web.Conversations.FounderWelcome welcome)
    {
        _users = users;
        _roles = roles;
        _tenants = tenants;
        _halls = halls;
        _disciplines = disciplines;
        _settings = settings;
        _premises = premises;
        _amenities = amenities;
        _nearby = nearby;
        _powerQueue = powerQueue;
        _underName = underName;
        _db = db;
        _welcome = welcome;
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

        // The in-memory provider the unit tests use has no transactions; a relational store always does.
        await using var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;

        TenantId tenantId;
        HallId firstHall;
        try
        {
            firstHall = await AccountEndpoints.ProvisionStudioForUserAsync(
                user, request.DisplayName, request.StudioName, request.Email, _users, _roles, _tenants, _halls,
                cancellationToken, request.SpaceName, request.SpaceCapacity, slug).ConfigureAwait(false);

            tenantId = user.TenantId!.Value;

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

            if (request.Amenities is { Count: > 0 } || request.OwnAmenities is { Count: > 0 })
            {
                await _amenities.HandleAsync(
                    new SetPlaceAmenitiesCommand(tenantId, request.Amenities ?? [], request.OwnAmenities ?? [], request.Email),
                    cancellationToken).ConfigureAwait(false);
            }

            if (request.Nearby is { Count: > 0 })
                await _nearby.HandleAsync(new SetPlaceNearbyCommand(tenantId, request.Nearby, request.Email), cancellationToken).ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(request.PowerOutageQueue))
                await _powerQueue.HandleAsync(new SetPlacePowerOutageQueueCommand(tenantId, request.PowerOutageQueue, request.Email), cancellationToken).ConfigureAwait(false);

            // After the amenities and the nearby rows: the line may name only a row the space has.
            if (request.UnderNameKeys is { Count: > 0 })
                await _underName.HandleAsync(new SetPlaceUnderNameLineCommand(tenantId, request.UnderNameKeys, request.Email), cancellationToken).ConfigureAwait(false);

            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (IsSlugCollision(ex))
        {
            // The address was free when `FindBySlug` asked and taken by the time the tenant was written: `ix_tenants_slug` decides (it is the write that decides, the question is advisory).
            // The transaction is rolled back, so this is the same answer as a taken address asked up front.
            if (transaction is not null)
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);

            return new HostProvisioningResult(HostProvisioningOutcome.SlugTaken, "tenant.slug_taken");
        }
        catch
        {
            if (transaction is not null)
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);

            throw;
        }

        // D52-X60a — after the commit, so a rolled-back onboarding welcomes nobody: the space's role appeared, the founder's second welcome follows.
        _welcome.QueueTeaching(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.From(user.Id));

        return new HostProvisioningResult(HostProvisioningOutcome.Provisioned, null, tenantId, firstHall);
    }

    private static bool IsSlugCollision(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_tenants_slug" };

    private static HostProvisioningResult Invalid(string code) => new(HostProvisioningOutcome.Invalid, code);
}
