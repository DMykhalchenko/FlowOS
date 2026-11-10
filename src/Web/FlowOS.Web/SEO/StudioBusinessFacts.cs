// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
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
/// <param name="IsSportsActivityLocation">Every discipline the space teaches is in the <c>movement-body</c> direction (and there is at least one).</param>
public sealed record StudioBusinessFacts(
    string? ImageRef,
    double? Latitude,
    double? Longitude,
    IReadOnlyList<string> SameAs,
    bool IsSportsActivityLocation,
    string TimeZoneId = StudioBusinessFacts.DefaultTimeZoneId)
{
    /// <summary>The zone a studio's class times are written in when the tenant carries none (every studio is in Ukraine today).</summary>
    public const string DefaultTimeZoneId = "Europe/Kyiv";

    /// <summary>The direction of the catalogue whose spaces are «a sports location» for schema.org (a yoga or dance space; not a gym, not a club).</summary>
    public const string MovementBodyDirection = "movement-body";

    /// <summary>Reads what the facts need from the caller's own scope (ADR-0014): the disciplines the space teaches, and the catalogue that says which direction each is in.</summary>
    public static async Task<StudioBusinessFacts> ReadAsync(IServiceProvider scope, Tenant tenant, CancellationToken cancellationToken)
    {
        var taught = await scope.GetRequiredService<ITenantTaughtDisciplinesReader>().GetAsync(tenant.Id, cancellationToken).ConfigureAwait(false);
        return From(tenant, taught, scope.GetRequiredService<ICatalogueReader>());
    }

    public static StudioBusinessFacts From(Tenant tenant, IReadOnlyList<string> taughtDisciplines, ICatalogueReader catalogue) =>
        new(
            tenant.Gallery.FirstOrDefault().Key ?? tenant.LogoRef,
            tenant.Coordinates?.Latitude,
            tenant.Coordinates?.Longitude,
            [.. tenant.SocialLinks.Select(l => l.Url)],
            IsMovementBodyOnly(taughtDisciplines, catalogue),
            string.IsNullOrWhiteSpace(tenant.TimeZoneId) ? DefaultTimeZoneId : tenant.TimeZoneId);

    // A discipline the catalogue does not know, or one with no direction, is NOT movement-body: the subtype is claimed only when every discipline is known to be.
    internal static bool IsMovementBodyOnly(IReadOnlyList<string> taughtDisciplines, ICatalogueReader catalogue) =>
        taughtDisciplines.Count > 0
        && taughtDisciplines.All(d => catalogue.TryGet(CatalogueKind.Discipline, d, out var entry)
                                      && string.Equals(entry.Group, MovementBodyDirection, StringComparison.Ordinal));
}
