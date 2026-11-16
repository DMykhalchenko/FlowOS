// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.SEO;

/// <summary>
/// The facts a studio's <c>LocalBusiness</c> markup adds to name, address and phone (#9977, baseline §5): the picture, the coordinates, the studio's own accounts elsewhere, and whether the space is a movement-body space.
/// Built ONCE, from the tenant, and carried by both pages that describe the business (<c>/s/{slug}</c> and <c>/s/{slug}/classes</c>), so the two cannot disagree about what one entity is.
/// </summary>
/// <param name="ImageRef">The opaque media ref of the studio's cover (the first photo of its gallery), else its logo; the page composes <c>/media/{ref}</c>. Null when there is neither.</param>
/// <param name="SameAs">The studio's public social accounts, in the canon render order.</param>
/// <param name="District">The neighbourhood the space's owner picked (#10213, «Поділ»), only while it is on the list of the city its address names; null otherwise. People search by it («йога на Подолі»).</param>
/// <param name="IsSportsActivityLocation">Every discipline the space teaches is in the <c>movement-body</c> direction (and there is at least one).</param>
/// <param name="Disciplines">The discipline slugs the space teaches (its published classes, in slug order) — what the page title names (#10314 → #10315). Empty when none.</param>
public sealed record StudioBusinessFacts(
    string? ImageRef,
    double? Latitude,
    double? Longitude,
    IReadOnlyList<string> SameAs,
    bool IsSportsActivityLocation,
    string TimeZoneId = StudioBusinessFacts.DefaultTimeZoneId,
    District? District = null,
    IReadOnlyList<string>? Disciplines = null,
    // DEC-413 item 7 — the city the district sits in, for containedInPlace; set only together with a District.
    City? City = null,
    // DEC-413 item 4 — what the space stated about its premises, in the viewer's language; only the kinds the markup names.
    IReadOnlyList<AmenityFeatureFact>? Amenities = null)
{
    /// <summary>The zone a studio's class times are written in when the tenant carries none (every studio is in Ukraine today).</summary>
    public const string DefaultTimeZoneId = "Europe/Kyiv";

    /// <summary>The direction of the catalogue whose spaces are «a sports location» for schema.org (a yoga or dance space; not a gym, not a club).</summary>
    public const string MovementBodyDirection = "movement-body";

    /// <summary>Reads what the facts need from the caller's own scope (ADR-0014): the disciplines the space teaches, and the catalogue that says which direction each is in.</summary>
    public static async Task<StudioBusinessFacts> ReadAsync(IServiceProvider scope, Tenant tenant, CancellationToken cancellationToken)
    {
        var taught = await scope.GetRequiredService<ITenantTaughtDisciplinesReader>().GetAsync(tenant.Id, cancellationToken).ConfigureAwait(false);
        var conditions = await scope.GetRequiredService<GetPlaceConditionsHandler>()
            .HandleAsync(new GetPlaceConditionsQuery(tenant.Id, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName), cancellationToken).ConfigureAwait(false);
        return From(tenant, taught, scope.GetRequiredService<ICatalogueReader>(), scope.GetService<ICityReference>(), AmenityFeatureFact.From(conditions));
    }

    public static StudioBusinessFacts From(
        Tenant tenant, IReadOnlyList<string> taughtDisciplines, ICatalogueReader catalogue, ICityReference? cities = null, IReadOnlyList<AmenityFeatureFact>? amenities = null) =>
        new(
            tenant.Gallery.FirstOrDefault().Key ?? tenant.LogoRef,
            tenant.Coordinates?.Latitude,
            tenant.Coordinates?.Longitude,
            [.. tenant.SocialLinks.Select(l => l.Url)],
            IsMovementBodyOnly(taughtDisciplines, catalogue),
            string.IsNullOrWhiteSpace(tenant.TimeZoneId) ? DefaultTimeZoneId : tenant.TimeZoneId,
            DistrictOf(tenant, cities),
            taughtDisciplines,
            CityOf(tenant, cities),
            amenities);

    // A stored slug counts only while it is on the list of the city the address names NOW: a space that moved city must not carry a stale district onto a public page.
    internal static District? DistrictOf(Tenant tenant, ICityReference? cities) =>
        cities is not null && cities.TryResolveLocality(tenant.AddressLocality, out var city) && city.TryGetDistrict(tenant.AddressDistrict, out var district)
            ? district
            : null;

    // The city goes with its district (item 7): it exists only when the district does, so the markup never names a city the page does not say.
    internal static City? CityOf(Tenant tenant, ICityReference? cities) =>
        cities is not null && cities.TryResolveLocality(tenant.AddressLocality, out var city) && city.TryGetDistrict(tenant.AddressDistrict, out _)
            ? city
            : null;

    // A discipline the catalogue does not know, or one with no direction, is NOT movement-body: the subtype is claimed only when every discipline is known to be.
    internal static bool IsMovementBodyOnly(IReadOnlyList<string> taughtDisciplines, ICatalogueReader catalogue) =>
        taughtDisciplines.Count > 0
        && taughtDisciplines.All(d => catalogue.TryGet(CatalogueKind.Discipline, d, out var entry)
                                      && string.Equals(entry.Group, MovementBodyDirection, StringComparison.Ordinal));
}
