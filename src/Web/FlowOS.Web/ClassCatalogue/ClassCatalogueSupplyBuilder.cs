// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Platform;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>
/// Turns the platform's open public slots into the catalogue's pages (visibility baseline §4.2): which city and which
/// discipline group each class belongs to, and how many classes and teachers every page therefore has. Pure — the
/// slots, the listable places, the city list and the taxonomy come in as values — so every refusal below is a unit test.
/// A class is on a page only if it passes ALL of: its discipline has a page group and is not confidential; its tenant is
/// one the public listing already lists (the listability rule is the directory client's, not restated here); and its
/// place resolves to a city in the reference list, or the class is online. The hiding of its teacher and the
/// «by invitation» exclusion were applied by the read that produced the slots.
/// </summary>
public static class ClassCatalogueSupplyBuilder
{
    public static class Reasons
    {
        public const string NoDiscipline = "no-discipline";
        public const string NoPageGroup = "no-page-group";
        public const string Confidential = "confidential-discipline";
        public const string TenantNotListable = "tenant-not-listable";
        public const string NoCity = "locality-not-in-city-list";
        public const string VenuelessInPerson = "venueless-in-person";
    }

    public static ClassCatalogueSupply Build(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        IReadOnlyList<PublicSlotDto> slots,
        IReadOnlyDictionary<Guid, ListablePlaceRef> placesByTenant,
        ICityReference cities,
        ICatalogueReader catalogue,
        IDisciplineTaxonomyReader taxonomy) =>
        Place(fromUtc, toUtc, slots, placesByTenant, cities, catalogue, taxonomy).Supply;

    /// <summary>The same decision as <see cref="Build"/>, keeping the classes it placed — the rows of a page are exactly the classes the counts were made from, so they cannot disagree.</summary>
    public static ClassCataloguePlacement Place(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        IReadOnlyList<PublicSlotDto> slots,
        IReadOnlyDictionary<Guid, ListablePlaceRef> placesByTenant,
        ICityReference cities,
        ICatalogueReader catalogue,
        IDisciplineTaxonomyReader taxonomy)
    {
        var confidential = taxonomy.GetAll().Where(e => e.Confidential).Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var notPlaced = new Dictionary<string, int>(StringComparer.Ordinal);
        var unknownLocalities = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var placed = new List<(string City, string Group, string? Teacher, PublicSlotDto Slot, ListablePlaceRef? Place, string? District)>();

        void Skip(string reason) => notPlaced[reason] = notPlaced.GetValueOrDefault(reason) + 1;

        foreach (var slot in slots)
        {
            if (string.IsNullOrWhiteSpace(slot.Discipline))
            {
                Skip(Reasons.NoDiscipline);
                continue;
            }

            // D52-X10b — a class of a confidential discipline whose leader owns the data is confidential in the one sense every reader asks (the slot's stamp), and the catalogue lists it with the bit and no counter (Q3).
            // One that is not stamped — a space's own class with an instructor, or any class while Release.Scheduling.ConfidentialClass is off, when nothing is stamped — stays out, as it always has.
            if (confidential.Contains(slot.Discipline) && !slot.Confidential)
            {
                Skip(Reasons.Confidential);
                continue;
            }

            if (ClassCatalogueGroups.Of(catalogue, slot.Discipline) is not { } group)
            {
                Skip(Reasons.NoPageGroup);
                continue;
            }

            string? city;
            string? district = null;
            ListablePlaceRef? classPlace = null;
            if (string.Equals(slot.Format, nameof(ClassFormat.Online), StringComparison.Ordinal))
            {
                // Online classes are one page per group, wherever the teacher or the space is; a venue-less teacher belongs here.
                if (slot.TenantId is { } onlineTenant && !placesByTenant.ContainsKey(onlineTenant))
                {
                    Skip(Reasons.TenantNotListable);
                    continue;
                }

                city = ICityReference.OnlineSlug;
                if (slot.TenantId is { } onlineOwner)
                    classPlace = placesByTenant[onlineOwner];
            }
            else if (slot.TenantId is not { } tenant)
            {
                Skip(Reasons.VenuelessInPerson);
                continue;
            }
            else if (!placesByTenant.TryGetValue(tenant, out var place))
            {
                Skip(Reasons.TenantNotListable);
                continue;
            }
            else if (!cities.TryResolveLocality(place.AddressLocality, out var resolved))
            {
                Skip(Reasons.NoCity);
                if (!string.IsNullOrWhiteSpace(place.AddressLocality))
                    unknownLocalities.Add(place.AddressLocality.Trim());
                continue;
            }
            else
            {
                city = resolved.Slug;
                classPlace = place;
                // #10317 — a stored district counts only while it is on the list of the city the address names now (the rule of StudioBusinessFacts.DistrictOf).
                if (resolved.TryGetDistrict(place.AddressDistrict, out var inCity))
                    district = inCity.Slug;
            }

            placed.Add((city, group.Key, TeacherKey(slot), slot, classPlace, district));
        }

        var pages = new List<ClassCataloguePage>();
        foreach (var byCity in placed.GroupBy(p => p.City).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            // The city's own page lists its classes grouped by discipline group; «online» has no such page, only /classes/online/{group}.
            if (byCity.Key != ICityReference.OnlineSlug)
                pages.Add(Page(byCity.Key, null, byCity));

            foreach (var byGroup in byCity.GroupBy(p => p.Group).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                pages.Add(Page(byCity.Key, byGroup.Key, byGroup));

                // #10317 — one page per district of the group's classes in this city; a class whose space has no district is on the city's page only.
                foreach (var byDistrict in byGroup.Where(p => p.District is not null).GroupBy(p => p.District!).OrderBy(g => g.Key, StringComparer.Ordinal))
                    pages.Add(Page(byCity.Key, byGroup.Key, byDistrict) with { District = byDistrict.Key });
            }
        }

        var supply = new ClassCatalogueSupply(
            fromUtc, toUtc, pages, slots.Count, slots.Count - placed.Count, notPlaced, [.. unknownLocalities]);
        return new ClassCataloguePlacement(supply, [.. placed.Select(p => new ClassCataloguePlaced(p.City, p.Group, p.Slot, p.Place) { District = p.District, Direction = DirectionOf(catalogue, p.Slot.Discipline!) })]);
    }

    private static string? DirectionOf(ICatalogueReader catalogue, string discipline) =>
        catalogue.TryGet(CatalogueKind.Discipline, discipline, out var entry) ? entry.Group : null;

    private static ClassCataloguePage Page(string city, string? group, IEnumerable<(string City, string Group, string? Teacher, PublicSlotDto Slot, ListablePlaceRef? Place, string? District)> classes)
    {
        var list = classes.ToList();
        return new ClassCataloguePage(city, group, list.Count, list.Select(c => c.Teacher).Where(t => t is not null).Distinct(StringComparer.Ordinal).Count());
    }

    // Who teaches it, as an opaque key: the practitioner's actor id when the class has one, else the roster name. A class with
    // neither names no teacher and adds none to the count — a page is not made to look like a choice by unknown people.
    private static string? TeacherKey(PublicSlotDto slot)
    {
        if (slot.InstructorActorId is { } actor)
            return "a:" + actor.ToString("N");
        if (slot.OwnerActorId is { } owner)
            return "a:" + owner.ToString("N");

        return string.IsNullOrWhiteSpace(slot.InstructorDisplayName) ? null : "n:" + slot.InstructorDisplayName.Trim().ToLowerInvariant();
    }
}
