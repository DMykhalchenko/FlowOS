using FlowOS.Web.WhatsNew;
using Xunit;

namespace FlowOS.Tests.Component;

// #8764 layer 4/4 — «N нових» on the «Що нового» row: the entries of the releases whose window ended after the person last looked.
public sealed class WhatsNewCountTests
{
    private static ChangelogRelease Release(string from, string to, int entries) =>
        new("w", DateOnly.Parse(from), DateOnly.Parse(to),
            Enumerable.Range(0, entries).Select(i => new ChangelogEntry(ChangelogAudience.Client, $"e{i}", i)).ToArray());

    private static readonly ChangelogRelease[] Releases =
        [Release("2026-10-19", "2026-10-25", 3), Release("2026-10-12", "2026-10-18", 2), Release("2026-10-05", "2026-10-11", 4)];

    [Fact]
    public void Since_CountsTheEntriesOfReleasesEndedAfterTheView() =>
        Assert.Equal(3, WhatsNewCount.Since(Releases, new DateTimeOffset(2026, 10, 20, 9, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Since_IsZero_WhenTheViewIsAfterEveryRelease() =>
        Assert.Equal(0, WhatsNewCount.Since(Releases, new DateTimeOffset(2026, 10, 27, 9, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Since_DoesNotCountAReleaseThatEndedOnTheDayOfTheView() =>
        Assert.Equal(0, WhatsNewCount.Since(Releases, new DateTimeOffset(2026, 10, 25, 23, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Since_CountsEverything_WhenTheViewIsBeforeAllReleases() =>
        Assert.Equal(9, WhatsNewCount.Since(Releases, new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero)));
}
