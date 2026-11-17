// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Places;

/// <summary>
/// The read model of a place's conditions for a surface that DRAWS them (the public «Умови», the class sheet's
/// badges): names already in the viewer's culture, grouped as the catalogue groups them, with the «немає:» line
/// resolved. The owner's values travel as values — the words around them («до 6 год», «в будівлі») belong to
/// the Web layer's resources, not here.
/// </summary>
public sealed record GetPlaceConditionsQuery(TenantId TenantId, string Culture);

public sealed record PlaceConditionItemDto(
    string Key,
    string Name,
    bool IsOwn,
    int? Hours = null,
    int? Floor = null,
    string? Choice = null,
    string? ShelterWhere = null,
    int? ShelterMinutes = null,
    string? ShelterOutcome = null,
    int? Pinned = null,
    int? ShelterTransferAfterMinutes = null,
    string? ShelterNote = null);

public sealed record PlaceConditionGroupDto(
    string Key,
    string Name,
    IReadOnlyList<PlaceConditionItemDto> Items,
    IReadOnlyList<string> Missing);

/// <param name="Groups">Every group that has something to say, in the catalogue's order; own amenities with no
/// known group are in a last group whose <c>Key</c> is <c>own</c> and whose <c>Name</c> is empty.</param>
/// <param name="Badges">The system amenities only (an own one has no key to rank), flattened and ordered for a
/// short strip: <c>Pinned</c> ascending first (the owner's top-8), then catalogue group order, then entry order.
/// A surface that has room for N takes the first N; <c>Total</c> is how many there are.</param>
/// <param name="UnderNameKeys">The keys of the line under the name of the space (D19-S3), in the order the host chose;
/// an amenity's key, or <c>nearby.</c> and a kind. Empty when none is chosen.</param>
public sealed record PlaceConditionsDto(
    IReadOnlyList<PlaceConditionGroupDto> Groups,
    IReadOnlyList<PlaceConditionItemDto> Badges,
    int Total,
    IReadOnlyList<string>? UnderNameKeys = null);

public sealed class GetPlaceConditionsHandler
{
    private const string AccessibilityGroup = "access";

    private readonly IPlaceCharacteristicsRepository _repository;
    private readonly ICatalogueReader _catalogue;

    public GetPlaceConditionsHandler(IPlaceCharacteristicsRepository repository, ICatalogueReader catalogue)
    {
        _repository = repository;
        _catalogue = catalogue;
    }

    public async Task<PlaceConditionsDto> HandleAsync(GetPlaceConditionsQuery query, CancellationToken cancellationToken)
    {
        var characteristics = await _repository.FindAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        if (characteristics is null || (characteristics.Amenities.Count == 0 && characteristics.OwnAmenities.Count == 0))
            return new PlaceConditionsDto([], [], 0, characteristics?.UnderNameKeys.ToList() ?? []);

        var uk = string.Equals(query.Culture, "uk", StringComparison.OrdinalIgnoreCase);
        string Name(string nameUk, string nameEn) => uk ? nameUk : nameEn;

        var declared = PlaceAmenitiesDto.From(characteristics);
        var entries = _catalogue.GetAll(CatalogueKind.Amenity);
        var groupsOfCatalogue = _catalogue.GetGroups(CatalogueKind.Amenity);
        var chosen = declared.Amenities.Select(a => a.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var knownGroups = groupsOfCatalogue.Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // «немає:» is shown only once the owner declared at least one thing of accessibility — silence about
        // access must not read as «nothing is accessible» (D48-A6, owner 2026-10-15).
        var declaredAccess =
            declared.Amenities.Any(a => _catalogue.TryGet(CatalogueKind.Amenity, a.Key, out var e)
                                        && string.Equals(e.Group, AccessibilityGroup, StringComparison.OrdinalIgnoreCase))
            || declared.OwnAmenities.Any(o => string.Equals(o.Group, AccessibilityGroup, StringComparison.OrdinalIgnoreCase));

        var groups = new List<PlaceConditionGroupDto>();
        var badges = new List<(PlaceConditionItemDto Item, int Order)>();
        var order = 0;

        foreach (var group in groupsOfCatalogue)
        {
            var items = new List<PlaceConditionItemDto>();
            foreach (var a in declared.Amenities)
            {
                if (!_catalogue.TryGet(CatalogueKind.Amenity, a.Key, out var entry)
                    || !string.Equals(entry.Group, group.Key, StringComparison.OrdinalIgnoreCase))
                    continue;
                var item = new PlaceConditionItemDto(
                    entry.Key, Name(entry.NameUk, entry.NameEn), IsOwn: false,
                    a.Hours, a.Floor, a.Choice, a.ShelterWhere, a.ShelterMinutes, a.ShelterOutcome, entry.Pinned,
                    a.ShelterTransferAfterMinutes, a.ShelterNote);
                items.Add(item);
                badges.Add((item, order++));
            }

            items.AddRange(declared.OwnAmenities
                .Where(o => string.Equals(o.Group, group.Key, StringComparison.OrdinalIgnoreCase))
                .Select(o => new PlaceConditionItemDto(o.Text, o.Text, IsOwn: true)));

            var missing = declaredAccess && string.Equals(group.Key, AccessibilityGroup, StringComparison.OrdinalIgnoreCase)
                ? entries.Where(e => string.Equals(e.Group, group.Key, StringComparison.OrdinalIgnoreCase)
                                     && !chosen.Contains(e.Key))
                    .Select(e => Name(e.NameUk, e.NameEn)).ToList()
                : [];

            if (items.Count > 0 || missing.Count > 0)
                groups.Add(new PlaceConditionGroupDto(group.Key, Name(group.NameUk, group.NameEn), items, missing));
        }

        // A stored own amenity may name a group the catalogue has since dropped; it is drawn, not lost.
        var ungrouped = declared.OwnAmenities
            .Where(o => o.Group is null || !knownGroups.Contains(o.Group))
            .Select(o => new PlaceConditionItemDto(o.Text, o.Text, IsOwn: true))
            .ToList();
        if (ungrouped.Count > 0)
            groups.Add(new PlaceConditionGroupDto("own", "", ungrouped, []));

        var ordered = badges
            .OrderBy(b => b.Item.Pinned ?? int.MaxValue)
            .ThenBy(b => b.Order)
            .Select(b => b.Item)
            .ToList();

        return new PlaceConditionsDto(groups, ordered, ordered.Count, characteristics.UnderNameKeys.ToList());
    }
}
