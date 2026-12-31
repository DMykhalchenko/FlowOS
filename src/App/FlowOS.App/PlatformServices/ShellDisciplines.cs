// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Taxonomy;

namespace FlowOS.App.PlatformServices;

// The names and the elements of the disciplines (#13874): the repository's own list, carried inside the app. One added after this build shows by its key until the next build.
public sealed class ShellDisciplines : IDisciplineTaxonomyReader
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private readonly IReadOnlyList<DisciplineTaxonomyEntry> _entries;
    private readonly Dictionary<string, string> _elements;

    private ShellDisciplines(IReadOnlyList<DisciplineTaxonomyEntry> entries)
    {
        _entries = entries;
        _elements = entries.ToDictionary(e => e.Name, e => e.Element, StringComparer.OrdinalIgnoreCase);
    }

    public static ShellDisciplines Read(Stream taxonomy) =>
        new([.. (JsonSerializer.Deserialize<Document>(taxonomy, Options)?.Disciplines ?? []).Select(d => new DisciplineTaxonomyEntry(
            d.Name.Trim(), d.Element, d.NameUk?.Trim(), DisciplinePrivacy.IsConfidential(d.Direction, d.Family), d.Synonyms, DisciplinePrivacy.IsSensitive(d.Direction, d.Family)))]);

    public bool TryGetElement(string disciplineName, out string element) => _elements.TryGetValue(disciplineName, out element!);

    public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => _entries;

    private sealed record Document(IReadOnlyList<Row>? Disciplines);
    private sealed record Row(string Name, string Element, string? NameUk, string? Direction, string? Family, IReadOnlyList<string>? Synonyms);
}
