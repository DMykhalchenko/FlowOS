// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Integrations.Application.PowerSchedule;
using System.Linq;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Admin;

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
        return tenant is null ? null : ToDto(tenant);
    }

    public async Task<FlowOS.Web.SEO.SpaceVisibilityChecklist?> GetVisibilityChecklistAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = await sp.GetRequiredService<ITenantRepository>().FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return null;

        var taught = await sp.GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.ITenantTaughtDisciplinesReader>().GetAsync(tenant.Id, cancellationToken).ConfigureAwait(false);
        var facts = FlowOS.Web.SEO.StudioBusinessFacts.From(tenant, taught, sp.GetRequiredService<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(), sp.GetRequiredService<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>());

        // The same read the public classes page and its Event list make, over the same window.
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var bookings = sp.GetRequiredService<FlowOS.Modules.Booking.Application.Queries.IBookingRepository>();
        var slots = await sp.GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.GetPublicClassCalendarHandler>().HandleAsync(
            new FlowOS.Modules.Scheduling.Application.Queries.GetPublicClassCalendarQuery(tenant.Id, now, now + FlowOS.Web.SEO.JsonLdSchemas.EventWindow),
            id => bookings.CountConfirmedForSlotAsync(tenant.Id, new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(id), cancellationToken),
            cancellationToken).ConfigureAwait(false);

        return FlowOS.Web.SEO.SpaceVisibilityChecklist.For(tenant, facts, taught, slots, now);
    }

    public async Task<FlowOS.Web.Platform.FirstTouchSources?> GetNewBookingsBySourceAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
            var (firstWeek, from) = FlowOS.Web.Platform.FirstTouchSources.WindowAt(now);
            var weeks = await sp.GetRequiredService<FlowOS.Modules.Booking.Application.Queries.GetFirstTouchBookingCountsQueryHandler>()
                .HandleAsync(new FlowOS.Modules.Booking.Application.Queries.GetFirstTouchBookingCountsQuery(from, now, tenantId), cancellationToken).ConfigureAwait(false);
            return FlowOS.Web.Platform.FirstTouchSources.From(weeks, firstWeek);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The line is a garnish of the checklist: a failed read costs it, never the settings.
            return null;
        }
    }

    public async Task SetSocialLinkAsync(TenantId tenantId, SocialNetwork network, string? value, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetTenantSocialLinkHandler>();
        await handler.HandleAsync(new SetTenantSocialLinkCommand(tenantId, network, value), cancellationToken).ConfigureAwait(false);
    }

    private static StudioSettingsDto ToDto(Tenant tenant) => new(
        tenant.Name,
        tenant.StreetAddress,
        tenant.AddressLocality,
        tenant.Telephone,
        tenant.GoogleBusinessProfileUrl,
        tenant.TimeZoneId,
        tenant.IsGoogleSignInEnabled,
        tenant.IsFacebookSignInEnabled,
        tenant.Coordinates?.Latitude,
        tenant.Coordinates?.Longitude,
        tenant.LogoRef,
        tenant.BillingContactEmail?.Value,
        tenant.About?.Text,
        tenant.SocialLinks.Select(l => new SocialLinkDto(l.Network.ToString(), l.Url)).ToList(),
        tenant.Gallery.Select(g => g.Key).ToList(),
        tenant.CancellationWindowHours,
        tenant.Accent?.Hex,
        tenant.AddressNote,
        tenant.AddressDistrict);

    public async Task SetAccentAsync(TenantId tenantId, string? hex, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UpdateTenantAccentHandler>();
        await handler.HandleAsync(new UpdateTenantAccentCommand(tenantId, hex), cancellationToken).ConfigureAwait(false);
    }

    public async Task RenameAsync(TenantId tenantId, string name, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RenameTenantHandler>();
        await handler.HandleAsync(new RenameTenantCommand(tenantId, name), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetAboutAsync(TenantId tenantId, string? about, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetStudioAboutHandler>();
        await handler.HandleAsync(new SetStudioAboutCommand(tenantId, about), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetBillingContactEmailAsync(TenantId tenantId, string? email, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetBillingContactEmailHandler>();
        await handler.HandleAsync(new SetBillingContactEmailCommand(tenantId, email), cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> UploadLogoAsync(TenantId tenantId, string contentType, byte[] bytes, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var uploads = scope.ServiceProvider.GetRequiredService<MediaUploadService>();
        var mediaRef = await uploads.UploadAsync(
            new MediaContent(bytes, contentType),
            // PublicTenant, not Tenant (#4109): the mark is rendered on the anonymous public studio
            // page, so it must stay readable without a matching tenant claim. Ownership (billing,
            // cascade-delete) is still tied to this tenant — only readability is unrestricted.
            MediaScope.ForPublicTenant(tenantId),
            cancellationToken).ConfigureAwait(false);
        return mediaRef.Key;
    }

    public async Task SetLogoAsync(TenantId tenantId, string? logoRef, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetTenantLogoHandler>();
        await handler.HandleAsync(new SetTenantLogoCommand(tenantId, logoRef), cancellationToken).ConfigureAwait(false);
    }

    public async Task<StudioSettingsDto> AddGalleryItemAsync(
        TenantId tenantId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var uploads = scope.ServiceProvider.GetRequiredService<MediaUploadService>();

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var mediaRef = await uploads.UploadAsync(
            new MediaContent(buffer.ToArray(), contentType),
            // PublicTenant, same as the logo (#4109): a gallery photo is rendered on the anonymous
            // public studio page, so it must stay readable without a matching tenant claim.
            MediaScope.ForPublicTenant(tenantId),
            cancellationToken).ConfigureAwait(false);

        var handler = scope.ServiceProvider.GetRequiredService<AddTenantGalleryItemHandler>();
        await handler.HandleAsync(new AddTenantGalleryItemCommand(tenantId, mediaRef), cancellationToken).ConfigureAwait(false);

        return await ReloadAsync(scope.ServiceProvider, tenantId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<StudioSettingsDto> RemoveGalleryItemAsync(TenantId tenantId, string itemRef, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RemoveTenantGalleryItemHandler>();
        await handler.HandleAsync(new RemoveTenantGalleryItemCommand(tenantId, itemRef), cancellationToken).ConfigureAwait(false);

        return await ReloadAsync(scope.ServiceProvider, tenantId, cancellationToken).ConfigureAwait(false);
    }

    public async Task ChangeAddressAsync(
        TenantId tenantId,
        string actor,
        string? streetAddress,
        string? addressLocality,
        string? addressNote,
        double? latitude,
        double? longitude,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ChangeStudioAddressHandler>();
        await handler.HandleAsync(
            new ChangeStudioAddressCommand(
                tenantId, actor, streetAddress, addressLocality, addressNote,
                GeoCoordinates.CreateOptional(latitude, longitude)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task ChangeDistrictAsync(TenantId tenantId, string actor, string? districtSlug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ChangeStudioDistrictHandler>();
        await handler.HandleAsync(new ChangeStudioDistrictCommand(tenantId, actor, districtSlug), cancellationToken).ConfigureAwait(false);
    }

    public async Task<StudioSettingsDto> ReorderGalleryAsync(TenantId tenantId, IReadOnlyList<string> order, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReorderTenantGalleryHandler>();
        await handler.HandleAsync(new ReorderTenantGalleryCommand(tenantId, order), cancellationToken).ConfigureAwait(false);

        return await ReloadAsync(scope.ServiceProvider, tenantId, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<StudioSettingsDto> ReloadAsync(IServiceProvider sp, TenantId tenantId, CancellationToken cancellationToken)
    {
        var repository = sp.GetRequiredService<ITenantRepository>();
        var tenant = await repository.FindAsync(tenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        return ToDto(tenant);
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

    public async Task SetCancellationWindowHoursAsync(TenantId tenantId, int hours, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetTenantCancellationWindowHandler>();
        await handler.HandleAsync(new SetTenantCancellationWindowCommand(tenantId, hours), cancellationToken).ConfigureAwait(false);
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

    public async Task<SpaceConditionsDto?> GetConditionsAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var amenities = await services.GetRequiredService<GetPlaceAmenitiesHandler>().HandleAsync(new GetPlaceAmenitiesQuery(tenantId), cancellationToken).ConfigureAwait(false);
        var nearby = await services.GetRequiredService<GetPlaceNearbyHandler>().HandleAsync(new GetPlaceNearbyQuery(tenantId), cancellationToken).ConfigureAwait(false);
        var power = await services.GetRequiredService<GetPlacePowerOutageHandler>().HandleAsync(new GetPlacePowerOutageQuery(tenantId), cancellationToken).ConfigureAwait(false);
        return new SpaceConditionsDto(
            amenities.Amenities, amenities.OwnAmenities, nearby.Nearby, amenities.UnderNameKeys ?? [], power.Queue,
            await QueuesAsync(services, tenantId, cancellationToken).ConfigureAwait(false));
    }

    // «No data, no field» (#10379): queues only with the flag on and a city whose region the platform reads a schedule for.
    private static async Task<IReadOnlyList<string>> QueuesAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        if (!services.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.IntegrationsPowerSchedule))
            return [];

        var tenant = await services.GetRequiredService<ITenantRepository>().FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return !string.IsNullOrWhiteSpace(tenant?.AddressLocality)
            && services.GetRequiredService<ICityReference>().TryResolveLocality(tenant.AddressLocality, out var city)
            && PowerScheduleRegions.RegionOfCity(city.Slug) is { } region
                ? services.GetRequiredService<PowerOutageWindowReader>().QueuesFor(region)
                : [];
    }

    public async Task SetAmenitiesAsync(TenantId tenantId, string actor, IReadOnlyList<PlaceAmenityDto> amenities, IReadOnlyList<OwnAmenityDto> own, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetPlaceAmenitiesHandler>()
            .HandleAsync(new SetPlaceAmenitiesCommand(tenantId, amenities, own, actor), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetNearbyAsync(TenantId tenantId, string actor, IReadOnlyList<PlaceNearbyItemDto> nearby, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetPlaceNearbyHandler>()
            .HandleAsync(new SetPlaceNearbyCommand(tenantId, nearby, actor), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetUnderNameAsync(TenantId tenantId, string actor, IReadOnlyList<string> keys, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetPlaceUnderNameLineHandler>()
            .HandleAsync(new SetPlaceUnderNameLineCommand(tenantId, keys, actor), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetPowerOutageQueueAsync(TenantId tenantId, string actor, string? queue, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetPlacePowerOutageQueueHandler>()
            .HandleAsync(new SetPlacePowerOutageQueueCommand(tenantId, queue, actor), cancellationToken).ConfigureAwait(false);
    }
}
