// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Resources;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Relationships;

// #6236 — the «Інтерес» strings, for BOTH surfaces that state them: the feed row and the detail sheet it
// opens. Read through AdminText (a static accessor over AdminResource) because a feed-item record has no DI
// and so no IStringLocalizer; the row and the sheet share one implementation, so a request never reads in
// two languages a single tap apart (the CollaborationRequestFormatter shape).
internal static class SessionInterestFormatter
{
    public static string StateLabel() => AdminText.Get("SessionInterest.StateLabel");

    // #11665 — the one word the practitioner's row ends in; every row there is unanswered.
    public static string RowWaiting() => AdminText.Get("SessionInterest.RowWaiting");

    // Never a raw actor id: a requester with no profile to name reads as this generic label, the same
    // fallback the sibling sheets use for an unresolvable counterparty.
    public static string StudentFallback() => AdminText.Get("SessionInterest.StudentFallback");

    // The practitioner as the STUDENT sees them — the same rule as StudentFallback, one side over.
    public static string PractitionerFallback() => AdminText.Get("SessionInterest.PractitionerFallback");

    // The student's reading of a request's status: text, never colour alone (component-canon §1). All five
    // states, because the student's list keeps a resolved request — the answer is what they are waiting to read.
    public static string StatusLabel(RequestStatus status) =>
        AdminText.Get($"SessionInterest.Status.{status}");

    // #6768 — the format the student chose. One wording for the picker that offers it and the fact that
    // states it back, so the two never drift.
    public static string FormatLabel(SessionFormat format) => AdminText.Get($"SessionInterest.Format.{format}");

    // The two the addressed sheet (D52-X29) offers; «Онлайн» belongs to the «Шукаю» form only (D52-X63).
    public static IReadOnlyList<PickerOption<SessionFormat>> FormatOptions() =>
        [.. new[] { SessionFormat.Individual, SessionFormat.Group }.Select(f => new PickerOption<SessionFormat>(f, FormatLabel(f)))];

    // «вт, чт · вечір» (D52-X63l): the days in week order, then the parts; a request made from a dated sheet names a time instead.
    // Resolved against the UI culture, with the same keys the «Шукаю» form uses.
    public static string When(SeekWhen when)
    {
        var days = Days(when);
        var part = when.Time is { } time
            ? time.ToString("HH:mm", CultureInfo.InvariantCulture)
            : string.Join(", ", SeekFormState.DayParts.Where(p => when.Parts.HasFlag(p)).Select(p => PublicText($"Seek.Part.{p}")));
        return ListRowFacts.JoinDetail(days, part) ?? string.Empty;
    }

    // The days alone, in week order: «вт, чт».
    public static string Days(SeekWhen when) =>
        string.Join(", ", SeekFormState.Week.Where(d => when.Days.HasFlag(d)).Select(d => PublicText($"Seek.Day.{d}")));

    private static readonly ResourceManager PublicStrings =
        new("FlowOS.Web.Resources.Localization.PublicResource", typeof(SessionInterestFormatter).Assembly);

    private static string PublicText(string key) => PublicStrings.GetString(key, CultureInfo.CurrentUICulture) ?? key;

    // A single INSTANT (RequestedWindow carries no end), on the STUDIO's clock — never ToLocalTime(), which
    // answers in the server's zone (UTC in the container, #3058). Day and time together, as EventDetail
    // renders a class's start, because the time is the whole content of the ask.
    public static string Window(DateTimeOffset startsAt, StudioTime studioTime) =>
        studioTime.ToDisplay(startsAt).ToString("d MMMM, HH:mm", CultureInfo.CurrentCulture);
}
