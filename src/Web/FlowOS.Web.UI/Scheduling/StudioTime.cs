// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using Microsoft.Extensions.Configuration;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// #3058 — the one place that knows what "19:00" means.
///
/// Slot instants were stored as local wall-time LABELLED UTC (<c>DateTimeStyles.AssumeUniversal</c> on
/// the admin's input) and rendered with <c>DateTimeOffset.ToLocalTime()</c>, which in Blazor Server runs
/// on the SERVER. On the staging container (<c>TZ</c> unset → UTC) that render is a no-op, so the two
/// errors cancelled exactly on screen and the defect was invisible where anyone was looking.
///
/// It is <b>not</b> invisible everywhere, and that is worth stating because it will be mistaken for a
/// regression: on a developer machine in Kyiv the read half shifts and nothing cancels — verified live,
/// a slot stored <c>2026-07-17 05:02:53Z</c> renders as <c>08:02</c>. So local runs have shown classes
/// three hours late all along.
///
/// <para><b>Owner ruling (2026-07-19):</b> store true UTC, render in the viewer's local time — and
/// explicitly do <i>not</i> build multi-timezone machinery, because in practice everyone is in one zone.
/// That is why this is a single configured zone rather than a per-tenant lookup threaded through forty
/// render sites: while one zone holds, "the studio's zone" and "the viewer's zone" are the same answer,
/// and the simpler one is the one that cannot drift out of sync with itself.</para>
///
/// <para><b>#3750 — a FORM FIELD is a display site, and that is the one #3058 missed.</b> It swept every
/// place that renders a time to a reader, but prefilling an edit form reads like loading data, not like
/// rendering, so <c>CreateSlotPage</c> wrote raw UTC into a field that <see cref="TryParseWallClock"/>
/// then read back as wall-clock. The two halves disagreed, so every save subtracted the offset — and
/// kept subtracting it, once per save, with no error and nothing on screen to notice. A default value
/// is the same trap (<c>SetDefaultTimes</c> offered "the next hour" three hours in the past). The rule:
/// <b>anything that ends up inside an input goes through <see cref="ToDisplay"/>, and everything that
/// comes back out goes through <see cref="TryParseWallClock"/></b> — both ends, or neither.</para>
///
/// <para>Not every field is an instant, though, and assuming so breaks a different thing: a membership's
/// validity window is a DATE (its guard compares <c>.Date</c>, #3077), so converting it to a studio
/// wall-clock instant moves a one-day pass onto the previous UTC day. Ask what the field MEANS before
/// applying the rule above — an instant, or a day.</para>
///
/// <para><see cref="FlowOS.Modules.Platform.Domain.Tenants.Tenant.TimeZoneId"/> already exists per tenant
/// and is the right home when a second zone becomes real. It is deliberately not used here yet: reading
/// it correctly means resolving the tenant at every display site, which is the machinery the ruling
/// declined. When that day comes, this class is the seam to change — nothing else calls
/// <c>ToLocalTime()</c> on a slot any more.</para>
/// </summary>
public sealed class StudioTime : IScheduleTimeZone, FlowOS.Modules.Gamification.Application.Rewards.IStreakTimeZone, FlowOS.Modules.Payments.Application.Quotas.IPaymentsTimeZone
{
    /// <summary>
    /// Kyiv, because that is where the studios are. Overridable via <c>Scheduling:TimeZoneId</c>.
    /// #5507 — this is the same literal as <see cref="Tenant.DefaultTimeZoneId"/>, stated once and
    /// referenced here rather than duplicated: the two constants drifting apart (this one "Europe/Kyiv",
    /// the domain one "UTC") is exactly the bug that issue fixed.
    /// </summary>
    public const string DefaultTimeZoneId = Tenant.DefaultTimeZoneId;

    private const string FormerDefaultTimeZoneId = "Europe/Kiev";

    private readonly TimeZoneInfo _zone;
    private readonly TimeProvider _clock;

    /// <param name="clock">
    /// #4860 — the seam that makes <see cref="Today"/> testable. Without it, every date-dependent
    /// behaviour built on this class can only be exercised on a day when it happens to break: the
    /// month-boundary defect #4860 fixed was invisible to a green suite for a month at a time and
    /// then red for three hours. Defaults to the system clock, so no caller changes.
    /// </param>
    public StudioTime(IConfiguration configuration, TimeProvider? clock = null)
    {
        var id = configuration["Scheduling:TimeZoneId"];
        _zone = Resolve(string.IsNullOrWhiteSpace(id) ? DefaultTimeZoneId : id);
        _clock = clock ?? TimeProvider.System;
    }

    public string Id => _zone.Id;

    /// <summary>#7341 — the zone the weeks of the online-class quota are drawn in; the studio's, like everything else on this clock. #7335 —
    /// and the weeks of a streak (DEC-403), and the months of the online-payment limit (DEC-433, #12216).</summary>
    public TimeZoneInfo Zone => _zone;

    /// <summary>
    /// Renders a true UTC instant for a human. Replaces <c>ToLocalTime()</c>, which answered with the
    /// SERVER's zone — the wrong question on a server that is deliberately UTC.
    /// </summary>
    public DateTimeOffset ToDisplay(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, _zone);

    /// <summary>
    /// Reads what an admin typed as a wall-clock time in the studio's zone and converts it to a true
    /// instant. This is the half that was mislabelling: <c>AssumeUniversal</c> asserted the typed text
    /// was already UTC, which made "19:00" mean 19:00Z instead of 16:00Z in summer Kyiv.
    /// </summary>
    public bool TryParseWallClock(string? text, out DateTimeOffset utc)
    {
        utc = default;
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var wall))
            return false;

        // An input that already carried an offset is an instant, not wall time — respect it rather than
        // re-interpreting it and shifting it a second time.
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var explicitOffset)
            && text?.IndexOfAny(['Z', '+']) >= 0)
        {
            utc = explicitOffset.ToUniversalTime();
            return true;
        }

        var unspecified = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
        utc = new DateTimeOffset(unspecified, _zone.GetUtcOffset(unspecified)).ToUniversalTime();
        return true;
    }

    /// <summary>
    /// The offset in force at a given instant. The migration needs this PER ROW: Kyiv is +3 in summer and
    /// +2 in winter, and the existing rows already span both, so a constant would corrupt half of them.
    /// </summary>
    public TimeSpan OffsetAt(DateTime wallClock) => _zone.GetUtcOffset(wallClock);

    /// <summary>
    /// Today's date AS THE STUDIO SEES IT. `DateTime.UtcNow.Date` is a different day for three hours every
    /// evening: at 22:00 in Kyiv it still answers yesterday, so a calendar built on it highlights the
    /// wrong cell exactly when someone is looking at tonight's class.
    /// </summary>
    public DateTime Today => TimeZoneInfo.ConvertTime(_clock.GetUtcNow(), _zone).Date;

    /// <summary>
    /// Now, on the same clock as <see cref="Today"/>. Whatever decides "is this already past" (the calendar's «Майбутні») reads it from here and not from
    /// DateTimeOffset.UtcNow, so a test that pins the clock pins both and a fixture anchored on today does not go stale at some hour of the day (#8330).
    /// </summary>
    public DateTimeOffset UtcNow => _clock.GetUtcNow();

    /// <summary>
    /// The instant a studio day begins — the boundary form, and the one that fails LOUDEST if it is wrong.
    ///
    /// Query ranges built at UTC midnight do not merely display an odd number, they change which rows come
    /// back: a class at 00:30 Kyiv on the 1st is 21:30Z on the last day of the PREVIOUS month, so a month
    /// window starting at 1st 00:00Z drops it entirely. It then renders perfectly — wherever it still
    /// appears. A wrong boundary looks like missing data, not like a wrong time, which is why display and
    /// query have to move together (#3058, found by Zenbook).
    /// </summary>
    public DateTimeOffset StartOfDay(DateTime studioDate) => FromWallClock(studioDate.Date);

    /// <summary>
    /// A wall-clock date+time in the studio's zone, as a true instant. The same conversion
    /// <see cref="TryParseWallClock"/> performs, for a caller that already holds the parts rather than
    /// the text — the schedule import, whose parser deliberately never resolves a zone and hands the
    /// Web layer a <c>DateOnly</c>/<c>TimeOnly</c> pair (#4338). Kyiv is +2 or +3 depending on the DATE,
    /// so the offset is read at that wall time and never taken as a constant.
    /// </summary>
    public DateTimeOffset FromWallClock(DateTime wallClock)
    {
        var wall = DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified);
        return new DateTimeOffset(wall, _zone.GetUtcOffset(wall)).ToUniversalTime();
    }

    /// <summary>
    /// The next full hour in the studio's wall clock and the end of a one-hour session from it, for a form that prefills its pickers (#8543).
    /// The start skips a wall time the zone does not have (03:00 on the spring-forward night), and the end is one real hour later as an
    /// INSTANT, then shown in the studio's clock: <c>start.AddHours(1)</c> on wall times gave 03:00 and 04:00, which are the same instant that night.
    /// Reads the clock seam, so a test that pins the clock pins this too.
    /// </summary>
    public (DateTime Start, DateTime End) NextFullHour() => NextFullHour(UtcNow);

    /// <summary>The same, from an instant the caller already holds: a page that validates against the real clock proposes from that same instant.</summary>
    public (DateTime Start, DateTime End) NextFullHour(DateTimeOffset nowUtc)
    {
        var local = ToDisplay(nowUtc).DateTime;
        var start = local.Date.AddHours(local.Hour + 1);
        if (_zone.IsInvalidTime(start)) start = start.AddHours(1);

        return (start, ToDisplay(FromWallClock(start).AddHours(1)).DateTime);
    }

    /// <summary>The instant after the last moment of a studio day — an exclusive upper bound.</summary>
    public DateTimeOffset EndOfDayExclusive(DateTime studioDate) => StartOfDay(studioDate.Date.AddDays(1));

    /// <summary>The instant a studio month begins.</summary>
    public DateTimeOffset StartOfMonth(int year, int month) => StartOfDay(new DateTime(year, month, 1));


    private static TimeZoneInfo Resolve(string id) => Resolve(id, TimeZoneInfo.FindSystemTimeZoneById);

    internal static TimeZoneInfo Resolve(string id, Func<string, TimeZoneInfo> find)
    {
        try
        {
            return find(id);
        }
        catch (TimeZoneNotFoundException) when (id != DefaultTimeZoneId)
        {
            // Failing loudly here would take the whole app down over a config typo; falling back to UTC
            // silently would reinstate exactly the bug this class exists to end. Name it and carry on
            // with the intended default, which is right for every studio that exists today.
            return Resolve(DefaultTimeZoneId, find);
        }
        catch (TimeZoneNotFoundException)
        {
            // Workaround: a device whose time zone data is older than 2022b (Android 10, #13817) knows Kyiv only by its former name — remove when the app's lowest Android carries the new one.
            return find(FormerDefaultTimeZoneId);
        }
    }
}
