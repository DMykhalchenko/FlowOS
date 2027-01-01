// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.App.PlatformServices;

// The directions, the families and the disciplines the catalogue «Заняття» names its pages by (#13990): the repository's own list, carried inside the app. Every other kind of the catalogue is the server's and is empty here.
public sealed class ShellCatalogue : ICatalogueReader
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private readonly IReadOnlyList<CatalogueGroup> _directions;
    private readonly IReadOnlyList<CatalogueEntry> _disciplines;
    private readonly Dictionary<string, CatalogueEntry> _byKey;

    private ShellCatalogue(IReadOnlyList<CatalogueGroup> directions, IReadOnlyList<CatalogueEntry> disciplines)
    {
        _directions = directions;
        _disciplines = disciplines;
        _byKey = disciplines.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);
    }

    public static ShellCatalogue Read(Stream taxonomy)
    {
        var document = JsonSerializer.Deserialize<Document>(taxonomy, Options);
        return new(
            [.. (document?.Directions ?? []).Select(d => new CatalogueGroup(
                d.Key, CatalogueKind.Discipline, d.NameUk, d.NameEn, [.. (d.Families ?? []).Select(f => new CatalogueFamily(f.Key, f.NameUk, f.NameEn, f.ClassesOfUk))], d.ClassesOfUk))],
            [.. (document?.Disciplines ?? []).Select(d => new CatalogueEntry(
                d.Name.Trim(), CatalogueKind.Discipline, d.NameUk?.Trim() ?? d.Name.Trim(), d.NameEn?.Trim() ?? d.Name.Trim(), d.Direction, d.Synonyms ?? [], d.Element, Family: d.Family))]);
    }

    public IReadOnlyList<CatalogueEntry> GetAll(CatalogueKind kind) => kind == CatalogueKind.Discipline ? _disciplines : [];

    public IReadOnlyList<CatalogueGroup> GetGroups(CatalogueKind kind) => kind == CatalogueKind.Discipline ? _directions : [];

    public bool TryGet(CatalogueKind kind, string key, out CatalogueEntry entry)
    {
        entry = null!;
        return kind == CatalogueKind.Discipline && _byKey.TryGetValue(key, out entry!);
    }

    private sealed record Document(IReadOnlyList<Direction>? Directions, IReadOnlyList<Discipline>? Disciplines);
    private sealed record Direction(string Key, string NameUk, string NameEn, IReadOnlyList<Family>? Families, string? ClassesOfUk);
    private sealed record Family(string Key, string NameUk, string NameEn, string? ClassesOfUk);
    private sealed record Discipline(string Name, string Element, string? NameUk, string? NameEn, string? Direction, string? Family, IReadOnlyList<string>? Synonyms);
}
