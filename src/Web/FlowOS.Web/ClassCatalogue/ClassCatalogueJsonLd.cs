// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Web.SEO;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>
/// The structured data of a catalogue page (visibility baseline §4.5 and §5, with #9977): a <c>BreadcrumbList</c> that mirrors the visible breadcrumbs, and — for a page that lists classes — an
/// <c>ItemList</c> of <c>Event</c>, one per class the page SHOWS (the first rows, at most 30), each in the context of its own space. It names no performer and no booker: a class's teacher is named in
/// markup only on the consent the studio's own page reads, which the catalogue does not, and nothing about a student is in it. A class with no space (a teacher's own online class) has no place to
/// name and no studio page to book on, so it is left out of the markup though it is on the page.
/// </summary>
internal static class ClassCatalogueJsonLd
{
    public static string Breadcrumbs(ClassCatalogueTarget target, string origin, ClassCatalogueText text, ICityReference cities, string rootName, string catalogueName)
    {
        var items = new List<(string Name, string Url, IReadOnlyList<string>? AlternateNames)> { (catalogueName, origin + "/practitioners", null) };
        if (target.City is null)
        {
            items.Add((rootName, origin + ClassCatalogueTarget.Root, null));
        }
        else if (target.City == ICityReference.OnlineSlug)
        {
            items.Add((cities.TryGetBySlug(target.City, out var online) ? online.NameUk : "Online", origin + target.Path, null));
        }
        else
        {
            var known = cities.TryGetBySlug(target.City, out var city);
            items.Add((known ? city!.NameUk : target.City, origin + new ClassCatalogueTarget(target.City, null).Path, known ? city!.AlternateNames : null));
            if (target.Group is { } group)
                items.Add((text.GroupName(group), origin + target.WithoutDistrict.Path, null));
            if (target.District is { } district)
            {
                var places = known && city!.TryGetDistrict(district, out var placeDistrict) ? placeDistrict.AlternateNames : null;
                items.Add((text.DistrictName(target.City, district), origin + target.Path, places));
            }
        }

        return JsonLdSchemas.BreadcrumbList(items);
    }

    public static string? Events(ClassCataloguePageContent page, int shown, string origin, ICityReference cities, Func<long, JsonLdSchemas.FirstClassOfferFacts>? firstClass = null)
    {
        if (page.Target.City is null)
            return null;

        var locality = page.Target.City != ICityReference.OnlineSlug && cities.TryGetBySlug(page.Target.City, out var city) ? city.NameUk : null;
        var classes = new List<(JsonLdSchemas.ClassEventFacts, JsonLdSchemas.EventListContext)>();
        foreach (var row in page.Rows.Take(shown))
        {
            if (row.SpaceSlug is not { } slug || row.SpaceName is not { } space)
                continue;

            // The offer says «in stock» from the free seats; a class that declares no capacity has no count to run out of, so it reads as available.
            var capacity = row.FreeSeats ?? 1;
            var facts = new JsonLdSchemas.ClassEventFacts(
                row.SlotId, row.Title, row.StartUtc, row.EndUtc, capacity, 0, row.PriceKopecks,
                row.Teacher, InstructorNameableInMarkup: false, ImageUrl: null, Description: null, HallName: null,
                Format: row.Online ? nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online) : nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson));
            classes.Add((facts, new JsonLdSchemas.EventListContext(
                origin, slug, JsonLdSchemas.BusinessId(origin, slug), space, row.Street, locality, StudioBusinessFacts.DefaultTimeZoneId, DateTimeOffset.MinValue,
                FirstClass: row.TrialKopecks is { } trial && firstClass is not null ? firstClass(trial) : null)));
        }

        return JsonLdSchemas.CatalogueEventList(classes);
    }
}
