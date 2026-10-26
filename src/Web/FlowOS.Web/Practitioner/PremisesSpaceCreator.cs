// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Leasing;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

public enum PremisesSpaceOutcome
{
    // The space exists with everything the wizard held.
    Created = 0,

    // Refused BEFORE the first write (a taken address, a blank name, a bound): nothing was created.
    Refused = 1,

    // The space exists and some of what was typed was not saved (`Code` names the first part): a legal state the person can complete in the settings, never an undo (DEC-376).
    CreatedPartially = 2,
}

// `FirstHallId` and `TermsNotSaved` are set once the space exists: a hall without its terms is the board NewSpaceNoRent, said once by the venues list.
public sealed record PremisesSpaceResult(PremisesSpaceOutcome Outcome, string? Code, Guid? FirstHallId = null, bool TermsNotSaved = false);

// Everything the five steps hold until «Створити» (docs/ui/pages/practitioner/venues/spec.md → *«Створити» — two entries*). The host builds the domain's own shapes, so the
// creator carries no wizard type and the wizard no write.
public sealed record PremisesSpaceRequest(
    string Name,
    string Slug,
    string? City,
    PremisesKind Kind,
    OperatingMode Mode,
    IReadOnlyList<PlaceAmenityDto> Amenities,
    IReadOnlyList<OwnAmenityDto> OwnAmenities,
    IReadOnlyList<PlaceNearbyItemDto> Nearby,
    RentalTermsForm Terms);

public interface IPremisesSpaceCreator
{
    Task<PremisesSpaceResult> CreateAsync(Guid userId, PremisesSpaceRequest request, CancellationToken cancellationToken);
}

// DEC-376, owner 2026-10-26 — «Створити» of «Новий простір». The person has no studio yet, so the one door that makes one (`HostProvisioning`) lays the tenant, kind and mode,
// the city, the Host role and the first hall; then the conditions and the shelter, «Поруч» and the hall's terms are saved against the tenant it returned. What the domain can
// refuse is asked before the first write (the address, the name, the kind and the mode — inside `HostProvisioning`); after it a failure of a later part leaves what was made
// without that part. The auth cookie is reissued by the caller that holds the HTTP response.
public sealed class PremisesSpaceCreator : IPremisesSpaceCreator
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IRentalTermsClient _terms;
    private readonly ILogger<PremisesSpaceCreator> _logger;

    public PremisesSpaceCreator(IServiceScopeFactory scopeFactory, IRentalTermsClient terms, ILogger<PremisesSpaceCreator> logger)
    {
        _scopeFactory = scopeFactory;
        _terms = terms;
        _logger = logger;
    }

    public async Task<PremisesSpaceResult> CreateAsync(Guid userId, PremisesSpaceRequest request, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var user = await services.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        if (user is null)
            return new PremisesSpaceResult(PremisesSpaceOutcome.Refused, "account.not_found");

        var email = user.Email ?? user.UserName ?? string.Empty;
        var provisioned = await services.GetRequiredService<HostProvisioning>().ProvisionAsync(
            user,
            new HostProvisioningRequest(
                request.Name.Trim(),
                request.Name.Trim(),
                email,
                request.Slug,
                City: request.City,
                Premises: new PremisesChoice(request.Kind, request.Mode),
                SpaceName: request.Name.Trim()),
            cancellationToken).ConfigureAwait(false);

        if (provisioned.Outcome != HostProvisioningOutcome.Provisioned || provisioned.TenantId is not { } tenantId || provisioned.FirstHallId is not { } hallId)
            return new PremisesSpaceResult(PremisesSpaceOutcome.Refused, provisioned.Code ?? provisioned.Outcome switch
            {
                HostProvisioningOutcome.AlreadyHasTenant => "tenant.already_exists",
                _ => "tenant.invalid",
            });

        var actor = email;
        string? firstFailure = null;

        _ = await Part(() => services.GetRequiredService<SetPlaceAmenitiesHandler>().HandleAsync(
            new SetPlaceAmenitiesCommand(tenantId, request.Amenities, request.OwnAmenities, actor), cancellationToken), tenantId);

        if (request.Nearby.Count > 0)
        {
            _ = await Part(() => services.GetRequiredService<SetPlaceNearbyHandler>().HandleAsync(
                new SetPlaceNearbyCommand(tenantId, request.Nearby, actor), cancellationToken), tenantId);
        }

        var termsSaved = await Part(() => _terms.SaveAsync(tenantId, request.Terms with { HallId = hallId.Value }, cancellationToken), tenantId);

        return firstFailure is null
            ? new PremisesSpaceResult(PremisesSpaceOutcome.Created, null, hallId.Value)
            : new PremisesSpaceResult(PremisesSpaceOutcome.CreatedPartially, firstFailure, hallId.Value, !termsSaved);

        async Task<bool> Part(Func<Task> save, TenantId tenant)
        {
            try
            {
                await save().ConfigureAwait(false);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "A part of the new space of tenant {TenantId} was not saved", tenant);
                firstFailure ??= ex is InvalidOperationException && DomainErrorLocalizer.IsDomainErrorCode(ex.Message) ? ex.Message : "space.part_not_saved";
                return false;
            }
        }
    }
}
