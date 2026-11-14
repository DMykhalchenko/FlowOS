// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.PowerSchedule;

/// <summary>
/// Which region file of the source a premises' city reads. The source has four files (kyiv, kyiv-region, dnipro, odesa — measured 2026-11-14), and a
/// space knows its CITY (the catalogue of cities resolves a free-text locality), not its oblast: so only a city that IS a file's city maps. Kyiv
/// oblast has no city in the catalogue and so no premises can resolve to it yet — a limit of the address, said here rather than guessed
/// (air-alarm-source-blueprint.md → Power schedules). A city that maps to nothing has no outage line and is never offered a queue.
/// </summary>
public static class PowerScheduleRegions
{
    private static readonly IReadOnlyDictionary<string, string> RegionByCitySlug = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["kyiv"] = "kyiv",
        ["dnipro"] = "dnipro",
        ["odesa"] = "odesa",
    };

    public static string? RegionOfCity(string? citySlug) =>
        citySlug is not null && RegionByCitySlug.TryGetValue(citySlug, out var region) ? region : null;

    /// <summary>A queue key as the host reads it: <c>GPV3.1</c> is «3.1».</summary>
    public static string QueueLabel(string queueKey) =>
        queueKey.StartsWith("GPV", StringComparison.Ordinal) ? queueKey[3..] : queueKey;
}
