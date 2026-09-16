// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Practitioner;

// #5655 — the «Запити» strings, for BOTH surfaces that state them: the feed row and the detail sheet it
// opens. Plain text rather than IStringLocalizer lookups, matching the precedent its sibling row
// formatters set (HostLeaseStateFormatter, RentChargeStateFormatter, DebtStateFormatter) — and used by
// the sheet too, the way HostLeaseDetail reads its own state words out of HostLeaseStateFormatter. One
// implementation, deliberately: a localized twin of these two strings would make the row and the sheet a
// single tap apart say the same fact in two different languages (caught in review).
//
// The wording is the find-space tile's: «Запит надіслано <дата>» is what the practitioner already read on
// the tile they sent it from (FindSpace.RequestedOn), so the two surfaces do not describe one request two
// ways. The date format is that tile's too — «14 вересня», not a dotted date — because this line is prose.
internal static class CollaborationRequestFormatter
{
    public static string StateLabel() => "очікує відповіді";

    // The frame is the STUDIO's, via StudioTime — never `ToLocalTime()`, which answers in the SERVER's
    // zone and is UTC in the container (#3058). This line renders a bare DATE with no time beside it, so a
    // reader has nothing to recover the right day from: a request sent 00:30 Kyiv would read as the
    // previous day, silently.
    public static string SentOn(DateTimeOffset invitedAt, StudioTime studioTime) =>
        $"Запит надіслано {SentDate(invitedAt, studioTime)}";

    public static string SentDate(DateTimeOffset invitedAt, StudioTime studioTime) =>
        studioTime.ToDisplay(invitedAt).ToString("d MMMM", CultureInfo.CurrentCulture);

    public static string StudioFallback() => "Студія";
}
