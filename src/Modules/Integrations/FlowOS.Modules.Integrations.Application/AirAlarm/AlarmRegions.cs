// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AirAlarm;

/// <summary>
/// The region of the alerts.in.ua map a premises is read against, decided by its CITY (the catalogue of cities resolves the free-text locality of the address).
/// <para>
/// The UIDs are the ones the provider's page lists for oblasts and Kyiv city (read 2026-11-14, <c>devs.alerts.in.ua</c> → «Location UID»). Only the OBLAST is known:
/// the UIDs of raions and hromadas are in the provider's own spreadsheet, which is not machine-readable here, so a space is read against its oblast and an
/// alarm anywhere in it counts — never narrower than the oblast, which can only over-report, and an oblast alarm never goes unseen. <b>Kyiv city is a unit of its own
/// (31), not part of Kyiv oblast (14)</b>: an alarm in the oblast is not an alarm in the city. A city the catalogue does not know has no region, and so no map.
/// </para>
/// </summary>
public static class AlarmRegions
{
    private static readonly IReadOnlyDictionary<string, AlarmRegion> ByCitySlug = new Dictionary<string, AlarmRegion>(StringComparer.Ordinal)
    {
        ["kyiv"] = new("м. Київ", "Київ", "Києва", ["31"]),
        ["lviv"] = new("Львівська область", "Львівська область", "Львівської області", ["27"]),
        ["kharkiv"] = new("Харківська область", "Харківська область", "Харківської області", ["22"]),
        ["odesa"] = new("Одеська область", "Одеська область", "Одеської області", ["18"]),
        ["dnipro"] = new("Дніпропетровська область", "Дніпропетровська область", "Дніпропетровської області", ["9"]),
        ["zaporizhzhia"] = new("Запорізька область", "Запорізька область", "Запорізької області", ["12"]),
        ["vinnytsia"] = new("Вінницька область", "Вінницька область", "Вінницької області", ["4"]),
        ["poltava"] = new("Полтавська область", "Полтавська область", "Полтавської області", ["19"]),
        ["chernihiv"] = new("Чернігівська область", "Чернігівська область", "Чернігівської області", ["25"]),
        ["ivano-frankivsk"] = new("Івано-Франківська область", "Івано-Франківська область", "Івано-Франківської області", ["13"]),
        ["uzhhorod"] = new("Закарпатська область", "Закарпатська область", "Закарпатської області", ["11"]),
        ["chernivtsi"] = new("Чернівецька область", "Чернівецька область", "Чернівецької області", ["26"]),
    };

    public static AlarmRegion? OfCity(string? citySlug) =>
        citySlug is not null && ByCitySlug.TryGetValue(citySlug, out var region) ? region : null;

    /// <summary>Every city slug that has a region: the catalogue and this table must not drift apart (a test holds them).</summary>
    public static IReadOnlyCollection<string> CitySlugs => ByCitySlug.Keys.ToList();
}
