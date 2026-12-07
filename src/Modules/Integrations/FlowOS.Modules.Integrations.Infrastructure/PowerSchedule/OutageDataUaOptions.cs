// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Infrastructure.PowerSchedule;

public sealed class OutageDataUaOptions
{
    public const string SectionName = "Integrations:PowerSchedule";

    /// <summary>Where the raw region files are read from (<c>outage-data-ua</c>, MIT: the notice stays with the data, see <c>NOTICE</c>).</summary>
    public string BaseAddress { get; set; } = "https://raw.githubusercontent.com/uapowerguardkit/outage-data-ua/main/data/";

    /// <summary>Only the regions the 2026-11-14 measurement found in the source (#10379 layer 1). A region without a file is not built for.</summary>
    public List<string> Regions { get; set; } = ["kyiv", "kyiv-region", "dnipro", "odesa"];

    /// <summary>One platform poll, not one per space; the source's own scraper runs about every five minutes.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(15);
}
