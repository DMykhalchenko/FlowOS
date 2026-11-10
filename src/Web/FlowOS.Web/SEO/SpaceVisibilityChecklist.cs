// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.SEO;

/// <summary>The eight things a search engine and a map need from a space's page (D52-V2, #9982, baseline §8), in the order the sheet lists them.</summary>
public enum VisibilityItem
{
    Photo = 0,
    Description = 1,
    AddressOnMap = 2,
    Phone = 3,
    Disciplines = 4,
    ClassesInTwoWeeks = 5,
    GoogleMapsLink = 6,
    PageAddress = 7,

    // The teacher's checklist (D52-V2a, board VisibilityChecklistTeach) — values appended, never renumbered.
    AboutMe = 8,
    Contact = 9,
}

/// <summary>What the visibility sheet draws: the items and their count — the space's eight and the teacher's six alike (D52-V2 / V2a).</summary>
public interface IVisibilityChecklist
{
    IReadOnlyList<VisibilityItemState> Items { get; }

    int DoneCount { get; }

    int Total { get; }
}

/// <param name="Item">Which item.</param>
/// <param name="Done">The fact is on the page and in the markup.</param>
/// <param name="Count">For <see cref="VisibilityItem.ClassesInTwoWeeks"/> only: how many classes the markup names (the cap of the Event list is not applied here).</param>
/// <param name="PageAddressIsPhone">For <see cref="VisibilityItem.PageAddress"/> only: the address of the page is a phone number, which is what makes it not done.</param>
public sealed record VisibilityItemState(VisibilityItem Item, bool Done, int? Count = null, bool PageAddressIsPhone = false);

/// <summary>
/// The completeness checklist of a SPACE's public page (D52-V2, #9982). Every item is computed from the SAME facts the public page and its markup read — <see cref="StudioBusinessFacts"/> for the picture and the point,
/// the tenant for the words, the address, the phone and the Google Maps link, the taught disciplines for the directions, and <see cref="JsonLdSchemas.UpcomingInWindow"/> for the classes — so «done» here means «a crawler reads it
/// there», and there is no second definition to drift from the first.
/// </summary>
public sealed record SpaceVisibilityChecklist(IReadOnlyList<VisibilityItemState> Items) : IVisibilityChecklist
{
    public int Total => Items.Count;

    public int DoneCount => Items.Count(i => i.Done);

    public bool IsComplete => DoneCount == Total;

    public VisibilityItemState this[VisibilityItem item] => Items.Single(i => i.Item == item);

    public static SpaceVisibilityChecklist For(
        Tenant tenant, StudioBusinessFacts facts, IReadOnlyList<string> taughtDisciplines, IReadOnlyList<PublicClassSlot> publicClasses, DateTimeOffset nowUtc) =>
        new([
            new(VisibilityItem.Photo, !string.IsNullOrWhiteSpace(facts.ImageRef)),
            new(VisibilityItem.Description, tenant.About is not null),
            new(VisibilityItem.AddressOnMap, !string.IsNullOrWhiteSpace(tenant.StreetAddress) && facts.Latitude is not null && facts.Longitude is not null),
            new(VisibilityItem.Phone, !string.IsNullOrWhiteSpace(tenant.Telephone)),
            new(VisibilityItem.Disciplines, taughtDisciplines.Count > 0),
            ClassesItem(publicClasses, nowUtc),
            new(VisibilityItem.GoogleMapsLink, !string.IsNullOrWhiteSpace(tenant.GoogleBusinessProfileUrl)),
            PageAddressItem(tenant.Slug),
        ]);

    private static VisibilityItemState ClassesItem(IReadOnlyList<PublicClassSlot> publicClasses, DateTimeOffset nowUtc)
    {
        var count = JsonLdSchemas.UpcomingInWindow(publicClasses, nowUtc).Count();
        return new(VisibilityItem.ClassesInTwoWeeks, count > 0, Count: count);
    }

    private static VisibilityItemState PageAddressItem(string slug)
    {
        var isPhone = PractitionerSlug.LooksLikePhone(slug);
        return new(VisibilityItem.PageAddress, !isPhone, PageAddressIsPhone: isPhone);
    }
}
