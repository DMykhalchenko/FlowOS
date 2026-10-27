// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.WhatsNew;

// «N нових» on the «Що нового» row of /me/account (#8764): the changelog entries of the releases whose window ended after the person last
// looked. A release counts as one unit of «new» by its end date, since that is when its notes are complete.
public static class WhatsNewCount
{
    public static int Since(IReadOnlyList<ChangelogRelease> releases, DateTimeOffset viewedAt)
    {
        var viewedOn = DateOnly.FromDateTime(viewedAt.UtcDateTime);
        return releases.Where(r => r.To > viewedOn).Sum(r => r.Entries.Count);
    }
}
