// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Integrations.Application.PowerSchedule;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Integrations.Infrastructure.PowerSchedule;

/// <summary>
/// The one platform poll of the power-outage schedules (#10379, DEC-409): every region file is read once per run, never per space.
/// A failed read or an unreadable file keeps the last good snapshot — whether it is still fresh enough to show is the reader's rule.
/// It creates no event, no notification and no slot change: the schedule is only information.
/// <para>
/// <c>lastUpdated</c> of a file is the scraper's own clock; it says the source is alive and decides nothing about the schedule. The
/// freshness of a schedule is the operator's stamp (<c>fact.update</c>), applied by <see cref="PowerOutageWindowReader"/>.
/// </para>
/// </summary>
public sealed class PowerSchedulePoller(
    IHttpClientFactory httpClients,
    IPowerScheduleSnapshots snapshots,
    IReleaseFlagGate flags,
    IOptions<OutageDataUaOptions> options,
    ILogger<PowerSchedulePoller> logger)
{
    public const string HttpClientName = "outage-data-ua";

    public async Task PollAsync(CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.IntegrationsPowerSchedule))
            return;

        var settings = options.Value;
        using var client = httpClients.CreateClient(HttpClientName);

        foreach (var region in settings.Regions)
        {
            try
            {
                var json = await client.GetStringAsync(new Uri(new Uri(settings.BaseAddress), $"{region}.json"), cancellationToken).ConfigureAwait(false);
                var schedule = OutageDataUaParser.Parse(json);
                if (schedule is null)
                {
                    logger.LogWarning("Power schedule of region {Region} could not be read (schema drift?); the last good snapshot is kept.", region);
                    continue;
                }

                snapshots.Set(schedule);
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning(ex, "Power schedule of region {Region} could not be fetched; the last good snapshot is kept.", region);
            }
        }
    }
}
