// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.PowerSchedule;

/// <summary>
/// One region's planned outages as the source published them: per local date, per queue key, the outage windows. A queue that is
/// absent from a day is a queue the reader could not understand (an unknown cell value), which is «no line», never «no outage».
/// </summary>
/// <param name="RegionId">The source's own region id (<c>kyiv</c>, <c>kyiv-region</c>, …).</param>
/// <param name="PublishedAt">When the operator last published (<c>fact.update</c>), NOT when the scraper last ran (<c>lastUpdated</c>, which only says the poll worked).</param>
/// <param name="Days">Outage windows by local date (Europe/Kyiv) and queue key.</param>
/// <param name="Queues">Every queue key the region publishes, for the premises setting.</param>
public sealed record PowerRegionSchedule(
    string RegionId,
    DateTimeOffset PublishedAt,
    IReadOnlyDictionary<DateOnly, IReadOnlyDictionary<string, IReadOnlyList<PowerOutageWindow>>> Days,
    IReadOnlyList<string> Queues);
