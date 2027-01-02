// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Relationships;

namespace FlowOS.Web.Scheduling;

// #14117 — «Усі дати» of a class for a caller that is not a page: what EventDetail shows, behind the same flag. Null when there is no other date to offer.
internal sealed class ClassSeriesDates(ISeriesDatesClient dates, IReleaseFlagGate releases, ILogger<ClassSeriesDates> logger)
{
    /// <summary><paramref name="booked"/>: the date the person already holds is not offered to them again.</summary>
    public async Task<IReadOnlyList<SeriesDateRow>?> ReadAsync(Guid slotId, bool booked, CancellationToken cancellationToken)
    {
        if (!releases.IsEnabled(ReleaseFlags.RelationshipsSeek))
            return null;

        try
        {
            var rows = await dates.GetAsync(slotId, cancellationToken).ConfigureAwait(false);
            if (rows.All(r => r.SlotId == slotId))
                return null;

            return booked ? [.. rows.Where(r => r.SlotId != slotId)] : rows;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A line of the sheet, not the sheet.
            logger.LogWarning(ex, "The dates of the series of class {SlotId} could not be read.", slotId);
            return null;
        }
    }
}
