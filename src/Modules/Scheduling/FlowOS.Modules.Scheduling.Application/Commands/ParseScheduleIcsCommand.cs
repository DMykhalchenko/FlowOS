// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Imports;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// Google v2 G1 (#10255) — a Google Calendar (or any iCalendar) export as one more source for the schedule import. The result is the same
// ScheduleImportResult the pasted-table parser returns, so it feeds the same review step and the same confirm: a row is a draft or a
// visible failure, never silently gone.
//
// An .ics file has no capacity and no discipline, which a slot requires: DefaultCapacity is the studio's own answer for the whole file, and
// a title that is itself a known discipline keeps it, otherwise DefaultDiscipline fills it (null leaves an unmatched row as a failure to fix).
// Dates are wall-clock in the studio's zone — StudioTimeZoneId is the IANA id the caller already knows; this layer converts nothing else.
// From and Until bound the expansion of recurring classes (an unbounded RRULE has no end); an event outside the window is not a row.
public sealed record ParseScheduleIcsCommand(
    TenantId TenantId,
    string IcsText,
    string StudioTimeZoneId,
    DateOnly From,
    DateOnly Until,
    int DefaultCapacity,
    string? DefaultDiscipline);

public sealed class ParseScheduleIcsHandler
{
    // A weekly class over a year is ~52 rows; a daily one is the realistic ceiling. Past this the rest is reported, not expanded.
    public const int MaxRows = 400;

    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public ParseScheduleIcsHandler(IHallRepository halls, IDisciplineTaxonomyReader taxonomy)
    {
        _halls = halls;
        _taxonomy = taxonomy;
    }

    private sealed record Candidate(DateTime SortKey, Func<int, ScheduleImportRowResult> Build);

    public async Task<ScheduleImportResult> HandleAsync(ParseScheduleIcsCommand command, CancellationToken cancellationToken)
    {
        var text = command.IcsText ?? string.Empty;
        if (!IcsCalendarReader.LooksLikeCalendar(text))
            return new ScheduleImportResult([
                ScheduleImportRowResult.Failure(new ScheduleImportRow(1, Truncate(text.Trim())), DomainErrorCodes.Schedule.IcsNotACalendar)]);

        var studioZone = TimeZoneInfo.FindSystemTimeZoneById(command.StudioTimeZoneId);
        var halls = await _halls.GetByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

        var events = IcsCalendarReader.Read(text);
        var masters = events.Where(e => e.RecurrenceId is null).ToList();
        var overrides = events.Where(e => e.RecurrenceId is not null).ToList();
        var consumed = new HashSet<IcsEvent>();
        var candidates = new List<Candidate>();

        foreach (var master in masters)
        {
            if (master.IsCancelled)
                continue;

            Expand(master, overrides, consumed, command, studioZone, halls, candidates);
        }

        // A moved instance whose original date lies outside the window (or whose series is not in the file) is still a class on its own date.
        foreach (var orphan in overrides.Where(o => !consumed.Contains(o) && !o.IsCancelled))
            AddSingle(orphan, orphan, command, studioZone, halls, candidates);

        var rows = new List<ScheduleImportRowResult>();
        foreach (var candidate in candidates.OrderBy(c => c.SortKey))
        {
            if (rows.Count >= MaxRows)
            {
                rows.Add(ScheduleImportRowResult.Failure(
                    new ScheduleImportRow(rows.Count + 1, $"…more than {MaxRows} classes in the window"), DomainErrorCodes.Schedule.IcsTooManyOccurrences));
                break;
            }

            rows.Add(candidate.Build(rows.Count + 1));
        }

        return new ScheduleImportResult(rows);
    }

    private void Expand(
        IcsEvent master,
        List<IcsEvent> overrides,
        HashSet<IcsEvent> consumed,
        ParseScheduleIcsCommand command,
        TimeZoneInfo studioZone,
        IReadOnlyList<Hall> halls,
        List<Candidate> candidates)
    {
        if (master.RecurrenceRule is null)
        {
            AddSingle(master, master, command, studioZone, halls, candidates);
            return;
        }

        if (Fail(master, command, studioZone, out var zone, out var length, out var failure))
        {
            candidates.Add(Failed(master, failure!));
            return;
        }

        var rule = IcsRecurrenceRule.Parse(master.RecurrenceRule);
        if (rule is null)
        {
            candidates.Add(Failed(master, DomainErrorCodes.Schedule.IcsRecurrenceUnsupported));
            return;
        }

        var start = master.Start!.Value;
        var horizonUtc = TimeZoneInfo.ConvertTimeToUtc(
            command.Until.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Unspecified), studioZone);
        var horizonLocal = TimeZoneInfo.ConvertTimeFromUtc(horizonUtc, zone);

        var excluded = master.ExcludedDates.Select(x => InstantOrDate(x, studioZone, out var date) is { } i ? (Instant: i, Date: (DateOnly?)null) : (Instant: default(DateTime), Date: date)).ToList();

        foreach (var occurrence in rule.Expand(start.Local, horizonLocal, u => master.Start!.Value.IsUtc ? null : TimeZoneInfo.ConvertTimeFromUtc(u, zone)))
        {
            var instant = ToUtc(occurrence, zone);
            if (excluded.Any(x => x.Date is { } d ? d == DateOnly.FromDateTime(occurrence) : x.Instant == instant))
                continue;

            var moved = overrides.FirstOrDefault(o =>
                o.Uid == master.Uid && o.RecurrenceId is { } r && InstantOrDate(r, studioZone, out _) is { } ri && ri == instant);
            if (moved is not null)
            {
                consumed.Add(moved);
                if (!moved.IsCancelled)
                    AddSingle(moved, moved, command, studioZone, halls, candidates);

                continue;
            }

            AddOccurrence(master, instant, length, command, studioZone, halls, candidates);
        }
    }

    private void AddSingle(
        IcsEvent source, IcsEvent detail, ParseScheduleIcsCommand command, TimeZoneInfo studioZone,
        IReadOnlyList<Hall> halls, List<Candidate> candidates)
    {
        if (Fail(source, command, studioZone, out var zone, out var length, out var failure))
        {
            candidates.Add(Failed(source, failure!));
            return;
        }

        AddOccurrence(detail, ToUtc(source.Start!.Value.Local, zone), length, command, studioZone, halls, candidates);
    }

    private void AddOccurrence(
        IcsEvent detail, DateTime startUtc, TimeSpan length, ParseScheduleIcsCommand command, TimeZoneInfo studioZone,
        IReadOnlyList<Hall> halls, List<Candidate> candidates)
    {
        var start = TimeZoneInfo.ConvertTimeFromUtc(startUtc, studioZone);
        var date = DateOnly.FromDateTime(start);
        if (date < command.From || date > command.Until)
            return;

        var end = start + length;
        var raw = $"{detail.Summary} · {start:yyyy-MM-dd HH:mm}";

        candidates.Add(new Candidate(start, rowNumber =>
        {
            var row = new ScheduleImportRow(rowNumber, raw);
            if (string.IsNullOrWhiteSpace(detail.Summary))
                return ScheduleImportRowResult.Failure(row, DomainErrorCodes.Schedule.ImportTitleRequired);

            if (end.Date != start.Date)
                return ScheduleImportRowResult.Failure(row, DomainErrorCodes.Schedule.ImportTimeRangeInvalid);

            if (command.DefaultCapacity <= 0)
                return ScheduleImportRowResult.Failure(row, DomainErrorCodes.Schedule.ImportCapacityInvalid);

            // A title that is a discipline keeps it, by its taxonomy name or by the Ukrainian name a teacher actually writes in a calendar
            // («Віньяса», not `vinyasa`); anything else takes the file's default.
            var discipline = TitleDiscipline(detail.Summary) ?? command.DefaultDiscipline;
            if (string.IsNullOrWhiteSpace(discipline) || !_taxonomy.TryGetElement(discipline, out _))
                return ScheduleImportRowResult.Failure(row, DomainErrorCodes.Schedule.ImportDisciplineUnknown);

            var (hallId, unmatchedHall) = ParseScheduleImportHandler.MatchHall(detail.Location, halls);
            return ScheduleImportRowResult.Success(row, new ScheduleImportDraftSlot(
                detail.Summary, DateOnly.FromDateTime(start), TimeOnly.FromDateTime(start), TimeOnly.FromDateTime(end),
                command.DefaultCapacity, discipline, hallId, unmatchedHall, null, null, null, detail.Description));
        }));
    }

    private string? TitleDiscipline(string title)
    {
        if (_taxonomy.TryGetElement(title, out _))
            return title;

        return _taxonomy.GetAll().FirstOrDefault(d =>
            d.NameUk is { Length: > 0 } uk && string.Equals(uk.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase))?.Name;
    }

    private static Candidate Failed(IcsEvent source, string errorKey)
    {
        var sort = source.Start?.Local ?? DateTime.MinValue;
        var raw = $"{source.Summary} · {(source.Start is { } s ? s.Local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "?")}";
        return new Candidate(sort, n => ScheduleImportRowResult.Failure(new ScheduleImportRow(n, raw), errorKey));
    }

    // The checks every event needs before it can become a class: a start, not an all-day entry, a zone we can name, and a length.
    private static bool Fail(
        IcsEvent e, ParseScheduleIcsCommand command, TimeZoneInfo studioZone, out TimeZoneInfo zone, out TimeSpan length, out string? error)
    {
        zone = studioZone;
        length = TimeSpan.Zero;
        error = null;

        if (e.Start is not { } start)
        {
            error = DomainErrorCodes.Schedule.IcsEventUnreadable;
            return true;
        }

        if (start.IsDateOnly)
        {
            error = DomainErrorCodes.Schedule.IcsAllDayEvent;
            return true;
        }

        var resolved = ZoneOf(start, studioZone);
        if (resolved is null)
        {
            error = DomainErrorCodes.Schedule.IcsTimeZoneUnknown;
            return true;
        }

        zone = resolved;

        if (e.End is { } end)
        {
            if (end.IsDateOnly || ZoneOf(end, studioZone) is not { } endZone)
            {
                error = DomainErrorCodes.Schedule.IcsEventUnreadable;
                return true;
            }

            length = ToUtc(end.Local, endZone) - ToUtc(start.Local, zone);
        }
        else if (e.Duration is { } d)
        {
            length = d;
        }
        else
        {
            error = DomainErrorCodes.Schedule.IcsEventUnreadable;
            return true;
        }

        if (length <= TimeSpan.Zero)
        {
            error = DomainErrorCodes.Schedule.ImportTimeRangeInvalid;
            return true;
        }

        return false;
    }

    private static TimeZoneInfo? ZoneOf(IcsTime t, TimeZoneInfo studioZone)
    {
        if (t.IsUtc)
            return TimeZoneInfo.Utc;

        if (t.TzId is null)
            return studioZone;

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(t.TzId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }
    }

    // A wall-clock time that does not exist in the zone (the spring-forward gap) is read the way calendar apps read it: an hour later.
    private static DateTime ToUtc(DateTime local, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeToUtc(zone.IsInvalidTime(local) ? local.AddHours(1) : local, zone);

    // An EXDATE / RECURRENCE-ID is a full instant for a timed series; a date-only one names a whole day, returned through `date`.
    private static DateTime? InstantOrDate(IcsTime t, TimeZoneInfo studioZone, out DateOnly date)
    {
        date = DateOnly.FromDateTime(t.Local);
        if (t.IsDateOnly)
            return null;

        return ZoneOf(t, studioZone) is { } z ? ToUtc(t.Local, z) : null;
    }

    private static string Truncate(string s) => s.Length <= 80 ? s : s[..80] + "…";
}
