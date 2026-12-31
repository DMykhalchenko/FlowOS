// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Geo;

/// <summary>
/// #10923 (owner 19.11) — the order of the phone catalogue's city chips. The chosen city leads; then the city the person is likely in, from the first source that has one and the catalogue lists
/// (the city the guest chose before, then the proxy's IP city — profile city is a later source); then the catalogue's own order. It is an order only: nothing is filtered or selected by it.
/// </summary>
public static class PhoneCityOrder
{
    // The proxy names a city in English (Kyiv, Kiev, Odessa…); the catalogue holds the names as hosts wrote them. A small table, not a geocoder: an unknown city is simply not matched.
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Kyiv"] = "Київ",
        ["Kiev"] = "Київ",
        ["Lviv"] = "Львів",
        ["Lvov"] = "Львів",
        ["Odesa"] = "Одеса",
        ["Odessa"] = "Одеса",
        ["Dnipro"] = "Дніпро",
        ["Dnipropetrovsk"] = "Дніпро",
        ["Kharkiv"] = "Харків",
        ["Kharkov"] = "Харків",
        ["Zaporizhzhia"] = "Запоріжжя",
    };

    public static IReadOnlyList<string> Order(IReadOnlyList<string> localities, string? chosen, params string?[] likely)
    {
        var lead = new List<string>();
        Add(chosen);
        foreach (var city in likely)
            Add(city);

        return [.. lead, .. localities.Where(l => !lead.Contains(l, StringComparer.OrdinalIgnoreCase))];

        void Add(string? city)
        {
            if (string.IsNullOrWhiteSpace(city))
                return;

            var name = city.Trim();
            var listed = localities.FirstOrDefault(l => string.Equals(l, name, StringComparison.OrdinalIgnoreCase))
                ?? (Aliases.TryGetValue(name, out var alias) ? localities.FirstOrDefault(l => string.Equals(l, alias, StringComparison.OrdinalIgnoreCase)) : null);
            if (listed is not null && !lead.Contains(listed, StringComparer.OrdinalIgnoreCase))
                lead.Add(listed);
        }
    }
}
