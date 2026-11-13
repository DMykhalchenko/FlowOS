// SPDX-License-Identifier: Apache-2.0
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
    double? Longitude = null,
    // #4086 — the studio's brand mark, as the opaque media ref the aggregate stores. The surface composes
    // `/media/{ref}` itself; keeping the raw ref here means this DTO says exactly what the domain says.
    string? LogoRef = null,
    // #4304 — where FlowOS's own platform-subscription fiscal receipt is mailed (LiqPay rro_info
    // delivery_emails). Null is the common, legitimate "no receipt emailed yet" state.
    string? BillingContactEmail = null,
    // #5447 — the studio's own words about what this place is, shown on `/s/{slug}`. Null is the
    // ordinary state (every studio, the day the field ships) and renders no region at all.
    string? About = null,
    // #5499 — the studio's own accounts elsewhere, shown on `/s/{slug}`. Empty for every tenant until it
    // sets one; a network absent from the list is unset, not an empty row.
    IReadOnlyList<SocialLinkDto>? SocialLinks = null,
    // #5501 — the studio's own curated gallery, same shape as PractitionerProfileDto.GalleryRefs: bare
    // media keys, resolved to `/media/{ref}` at the render boundary. Trailing and defaulted for the
    // same reason as LogoRef/About above.
    // D52-P7(3): in order — the FIRST photo is the cover; there is no separate default ref any more.
    IReadOnlyList<string>? GalleryRefs = null,
    // #5621 — the studio's own booking-cancellation deadline, replacing the 24h literal every booking-
    // cancellation call site used to repeat. Defaulted, like every other field on this DTO after the
    // original eight — a caller that omits it is asking about the DTO's core identity, not this policy.
    int CancellationWindowHours = Tenant.DefaultCancellationWindowHours,
    // #7444, DEC-259 — the accent of the space's «Записатися» key as `#rrggbb`; null is «not chosen» (the screen shows the default olive).
    string? AccentHex = null,
    // D52-P8, #7444 — «Уточнення» after the street (floor, yard, entrance); null is none.
    string? AddressNote = null,
    // #10213 — the neighbourhood picked from the fixed list of the space's city (a slug of cities.json); null is none.
    string? AddressDistrict = null);

// #5499 — `Network` is the SocialNetwork member NAME, not its ordinal, same reason the stored column is:
// the canon order this list arrives in may gain a member without renumbering what is already stored.
public sealed record SocialLinkDto(string Network, string Url);

public interface IStudioSettingsClient
{
    Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// #9982, D52-V2 — the eight things a search engine and a map need from the space's page, each read from the facts the public page and its markup read (null when the space is gone). Its own scope, so the
    /// reads that feed it (tenant, taught disciplines, the public calendar of the next two weeks) never share a context with the page's other calls (ADR-0014).
    /// </summary>
    Task<FlowOS.Web.SEO.SpaceVisibilityChecklist?> GetVisibilityChecklistAsync(TenantId tenantId, CancellationToken cancellationToken) =>
        Task.FromResult<FlowOS.Web.SEO.SpaceVisibilityChecklist?>(null);

    /// <summary>
    /// D52-V2a (#9982) — «Нові записи · 4 тижні»: this space's own new bookings over the last four weeks by the channel of the person's first touch (the same data and window as <c>/platform/metrics</c>, narrowed to the tenant).
    /// Sums only; a source under 3 is folded into «Інше». Null when it could not be read — the screen then omits the line rather than drawing a zero.
    /// </summary>
    Task<FlowOS.Web.Platform.FirstTouchSources?> GetNewBookingsBySourceAsync(TenantId tenantId, CancellationToken cancellationToken) =>
        Task.FromResult<FlowOS.Web.Platform.FirstTouchSources?>(null);
    Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, double? latitude, double? longitude, CancellationToken cancellationToken);
    Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken);
    Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken);

    // #5621 — the studio's booking-cancellation deadline. Negative refused by the aggregate
    // (tenant.invalid_cancellation_window); zero is a legitimate value (cancellable right up to start).
    Task SetCancellationWindowHoursAsync(TenantId tenantId, int hours, CancellationToken cancellationToken);
    // The studio's public slug — the first segment of every public URL it owns (#2510). Read through this
    // already scope-isolated client rather than by injecting ITenantRepository into a feed source, which
    // would put a circuit-lifetime repository back on the drum's own circuit (ADR-0014).
    Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken);

    // #4086 — the studio's brand mark. Two calls, not one, because they are two different kinds of work:
    // the upload is IO against the media store and returns a ref, the set is a domain mutation. Splitting
    // them keeps the domain call testable without a media store, and lets the surface show its own error
    // for an upload that failed before any tenant state changed. A null ref CLEARS the logo.
    Task<string> UploadLogoAsync(TenantId tenantId, string contentType, byte[] bytes, CancellationToken cancellationToken);
    Task SetLogoAsync(TenantId tenantId, string? logoRef, CancellationToken cancellationToken);

    // #4304 — null (or blank) clears, same convention as SetLogoAsync's null ref.
    Task SetBillingContactEmailAsync(TenantId tenantId, string? email, CancellationToken cancellationToken);

    // #5447 — null (or blank) clears: a studio that empties the field has written nothing, which is what
    // the public front door renders as no region rather than as an empty one.
    Task SetAboutAsync(TenantId tenantId, string? about, CancellationToken cancellationToken);

    // D52-P6 (#7444): the space is renamed from its settings. Only the name changes — the slug, and with it `/s/{slug}` and every QR, stays. Blank or over the bound is refused by the
    // aggregate (`tenant.name_required`, `tenant.name_too_long`).
    Task RenameAsync(TenantId tenantId, string name, CancellationToken cancellationToken);

    // #7444, DEC-259 — each swatch saves itself (#2648); blank goes back to the default colour. A colour under AA (4.5 : 1) is refused by the domain with its ratio
    // (`TenantAccentContrastException`); the screen checks the same rule first, so a refusal here is the race, not the path.
    Task SetAccentAsync(TenantId tenantId, string? hex, CancellationToken cancellationToken);

    // #5499 — one network per call: this tab's rows each save on the change that leaves them (#2648), so
    // there is no batch to submit. Null (or blank) clears that network, same convention as SetAboutAsync.
    Task SetSocialLinkAsync(TenantId tenantId, SocialNetwork network, string? value, CancellationToken cancellationToken);

    // #5501 — one call for upload+add, same combined shape as PractitionerClient.AddGalleryItemAsync:
    // a gallery photo is one action, not an upload followed by a separate confirm (unlike the logo,
    // which swaps a single slot and so gets its own review step).
    Task<StudioSettingsDto> AddGalleryItemAsync(TenantId tenantId, string contentType, Stream stream, long size, CancellationToken cancellationToken);
    Task<StudioSettingsDto> RemoveGalleryItemAsync(TenantId tenantId, string itemRef, CancellationToken cancellationToken);

    // D52-P7(3): the whole new order of the gallery (a permutation of what is stored); the first photo is the cover.
    Task<StudioSettingsDto> ReorderGalleryAsync(TenantId tenantId, IReadOnlyList<string> order, CancellationToken cancellationToken);
    // D52-P8: the address as ONE value — street, city, the clarification and the pin in a single commit.
    Task ChangeAddressAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? addressNote, double? latitude, double? longitude, CancellationToken cancellationToken);

    /// <summary>#10213 — writes the district; refused unless it is on the list of the city the stored address resolves to. Blank clears it.</summary>
    Task ChangeDistrictAsync(TenantId tenantId, string actor, string? districtSlug, CancellationToken cancellationToken);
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
}
