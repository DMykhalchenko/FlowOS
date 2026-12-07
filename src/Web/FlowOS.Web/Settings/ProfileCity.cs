// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Web.Settings;

// #12375 (D52-X63d(2)) — a city the catalogue knows is stored under its catalogue name, so a space looking for a teacher matches it; anything else stays as typed.
internal static class ProfileCity
{
    public static string Normalise(string typed, ICityReference cities)
    {
        var city = typed.Trim();
        // The catalogue match ignores whatever follows a comma, so a region written there («Миколаїв, Львівська область») would be lost: only the country may follow.
        var comma = city.IndexOf(',');
        var onlyCountry = comma < 0 || city[(comma + 1)..].Trim().ToLowerInvariant() is "україна" or "ukraine";
        return onlyCountry && cities.TryResolveLocality(city, out var known) ? known.NameUk : city;
    }
}
