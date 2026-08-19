// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// Digest batching decisions (#2862), pure and testable. Only Low-priority Operational notifications are
// batchable (blueprint §Digest); everything else — Critical/Transactional, and Normal — delivers
// individually. An eligible notification requested while the recipient's cadence is Daily is held to the
// next daily boundary, at which point the digest worker collects and batches all such notifications for the
// recipient into one message per channel.
public static class DigestPolicy
{
    // The daily digest delivers at this UTC hour (~morning in the primary market). A per-user send-time is a
    // follow-up; a fixed hour keeps the first cut deterministic.
    public const int DailyDeliveryHourUtc = 8;

    public static bool IsEligible(NotificationClassification classification) =>
        classification is { Priority: NotificationPriority.Low, Category: NotificationCategory.Operational };

    // The UTC instant an eligible notification requested at nowUtc should batch-deliver, given the cadence.
    // Off → null (deliver individually now).
    public static DateTimeOffset? NextDeliveryUtc(DigestCadence cadence, DateTimeOffset nowUtc) =>
        cadence switch
        {
            DigestCadence.Daily => NextDailyBoundary(nowUtc),
            _ => null,
        };

    private static DateTimeOffset NextDailyBoundary(DateTimeOffset nowUtc)
    {
        var todayBoundary = new DateTimeOffset(
            nowUtc.Year, nowUtc.Month, nowUtc.Day, DailyDeliveryHourUtc, 0, 0, TimeSpan.Zero);
        return nowUtc < todayBoundary ? todayBoundary : todayBoundary.AddDays(1);
    }
}
