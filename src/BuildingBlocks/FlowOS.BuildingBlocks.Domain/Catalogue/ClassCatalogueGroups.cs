// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

/// <summary>A discipline group that has a page in the class catalogue: <c>/classes/{city}/{Key}</c> (#9976).</summary>
public sealed record ClassCatalogueGroup(string Key, string NameUk, string ClassesOfUk, string NameEn = "");

/// <summary>
/// Which discipline groups the class catalogue has pages for, and which group a discipline belongs to
/// (visibility baseline §4.1). The group is the taxonomy's <c>family</c> where the direction has families and
/// the <c>direction</c> where it has none; a single discipline («Hatha») is a filter on a page, never a page.
/// A group with no <c>classesOfUk</c> has no page — the form is data the owner ratifies, so a group is
/// opened by writing it, not by code.
/// </summary>
public static class ClassCatalogueGroups
{
    public static IReadOnlyList<ClassCatalogueGroup> All(ICatalogueReader reader)
    {
        var groups = new List<ClassCatalogueGroup>();
        foreach (var direction in reader.GetGroups(CatalogueKind.Discipline))
        {
            if (direction.Families is { Count: > 0 } families)
            {
                groups.AddRange(families
                    .Where(f => !string.IsNullOrWhiteSpace(f.ClassesOfUk))
                    .Select(f => new ClassCatalogueGroup(f.Key, f.NameUk, f.ClassesOfUk!, f.NameEn)));
            }
            else if (!string.IsNullOrWhiteSpace(direction.ClassesOfUk))
            {
                groups.Add(new ClassCatalogueGroup(direction.Key, direction.NameUk, direction.ClassesOfUk!, direction.NameEn));
            }
        }

        return groups;
    }

    /// <summary>A direction as a page of its own (#13166, D51-L11): <c>/classes/{city}/{Key}</c> holds the classes of all its groups. For a direction without families it is its group page.</summary>
    public static ClassCatalogueGroup? Direction(ICatalogueReader reader, string key) =>
        reader.GetGroups(CatalogueKind.Discipline).FirstOrDefault(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase)) is { } direction
            ? new ClassCatalogueGroup(direction.Key, direction.NameUk, direction.ClassesOfUk ?? string.Empty, direction.NameEn)
            : null;

    /// <summary>The page group of a stored discipline name, or null when its group has no page (or the discipline is unknown).</summary>
    public static ClassCatalogueGroup? Of(ICatalogueReader reader, string discipline)
    {
        if (!reader.TryGet(CatalogueKind.Discipline, discipline, out var entry))
            return null;

        var key = entry.Family ?? entry.Group;
        return key is null ? null : All(reader).FirstOrDefault(g => string.Equals(g.Key, key, StringComparison.OrdinalIgnoreCase));
    }
}
