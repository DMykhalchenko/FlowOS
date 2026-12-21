// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.CRM;

// The sub-tabs of «Учні» (DEC-277 D27-S3 + K5): segments by ATTENDANCE, mutually exclusive. A person who has
// never been Present at a class belongs to none of them and is found under «Усі» only.
public enum ClientSegment
{
    Walking = 1,
    New = 2,
    Gone = 3,
}

public static class ClientSegments
{
    // One constant for «нові», «ходять» and «зникли» (D27-K5) — never three thresholds that drift apart.
    public static readonly TimeSpan Threshold = TimeSpan.FromDays(30);

    // Нові — the first attendance within the threshold; Ходять — a visit within it and not new; Зникли — the
    // last visit older than it. A visit dated after `now` (a sealed class whose slot was moved forward later)
    // counts as recent, the same way the table draws it as its own date rather than «сьогодні».
    public static ClientSegment? Of(ClientVisitSummary? visits, DateTimeOffset now)
    {
        if (visits is null)
            return null;

        var since = now - Threshold;
        return visits switch
        {
            _ when visits.FirstVisitUtc >= since => ClientSegment.New,
            _ when visits.LastVisitUtc >= since => ClientSegment.Walking,
            _ => ClientSegment.Gone,
        };
    }
}
