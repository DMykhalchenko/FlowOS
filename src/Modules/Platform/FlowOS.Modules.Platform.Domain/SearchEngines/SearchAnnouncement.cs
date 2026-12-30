// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.SearchEngines;

// #13859 — «this public address was announced to the search engines (IndexNow), with this content time». Kept so that a restart does not announce the whole site again.
//
// Platform-global (IPlatformGlobal, DEC-075): the list is the platform's own sitemap, not a space's or a person's data. The key IS the address, so one address has one row.
public sealed class SearchAnnouncement : IPlatformGlobal
{
    public const int MaxPathLength = 512;

    // docs/operations/visibility-baseline-2026-11.md section 4.4: an address whose content keeps changing is announced at most once a day.
    public static readonly TimeSpan MinInterval = TimeSpan.FromDays(1);

    public string Path { get; private set; } = string.Empty;
    public DateTimeOffset? ContentModifiedAtUtc { get; private set; }
    public DateTimeOffset AnnouncedAtUtc { get; private set; }

    private SearchAnnouncement() { }

    public static SearchAnnouncement Record(string path, DateTimeOffset? contentModifiedAt, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var announcement = new SearchAnnouncement { Path = path };
        announcement.RecordAgain(contentModifiedAt, now);
        return announcement;
    }

    // An address without a content time says nothing about a change, so it is announced once and not again.
    public bool IsDue(DateTimeOffset? contentModifiedAt, DateTimeOffset now) =>
        WholeSecond(contentModifiedAt) is { } modified
        && (ContentModifiedAtUtc is not { } known || modified > known)
        && now - AnnouncedAtUtc >= MinInterval;

    public void RecordAgain(DateTimeOffset? contentModifiedAt, DateTimeOffset now)
    {
        ContentModifiedAtUtc = WholeSecond(contentModifiedAt);
        AnnouncedAtUtc = now.ToUniversalTime();
    }

    // The database keeps microseconds and a CLR value has more; without this the same time could read as newer than its own stored copy, every day.
    private static DateTimeOffset? WholeSecond(DateTimeOffset? moment) =>
        moment is { } value ? DateTimeOffset.FromUnixTimeSeconds(value.ToUnixTimeSeconds()) : null;
}
