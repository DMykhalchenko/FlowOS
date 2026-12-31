// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.App.PlatformServices;

// The cities and districts a request for a class may name (#13932): the repository's own list, carried inside the app. One added after this build is offered from the next build.
public sealed class ShellCities : ICityReference
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private ShellCities(IReadOnlyList<City> cities) => All = cities;

    public IReadOnlyList<City> All { get; }

    public static ShellCities Read(Stream cities) => new(JsonSerializer.Deserialize<Document>(cities, Options)?.Cities ?? []);

    public bool TryGetBySlug(string slug, out City city)
    {
        city = All.FirstOrDefault(c => c.Slug == slug)!;
        return city is not null;
    }

    // The app has no geocoder: a locality is matched as it is written, by the name or by one of its spellings.
    public bool TryResolveLocality(string? locality, out City city)
    {
        var asked = locality?.Trim();
        city = All.FirstOrDefault(c => c.Aliases.Prepend(c.NameUk).Contains(asked, StringComparer.OrdinalIgnoreCase))!;
        return city is not null;
    }

    private sealed record Document(IReadOnlyList<City>? Cities);
}
