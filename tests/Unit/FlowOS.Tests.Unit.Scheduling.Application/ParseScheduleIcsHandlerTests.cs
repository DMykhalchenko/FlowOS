using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class ParseScheduleIcsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private const string Kyiv = "Europe/Kyiv";

    private static string Calendar(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Google Inc//Google Calendar//EN\r\n" + string.Join("\r\n", events) + "\r\nEND:VCALENDAR\r\n";

    private static string Event(string uid, string summary, params string[] lines) =>
        "BEGIN:VEVENT\r\nUID:" + uid + "\r\nSUMMARY:" + summary + "\r\n" + string.Join("\r\n", lines) + "\r\nEND:VEVENT";

    private static async Task<FlowOS.Modules.Scheduling.Application.Commands.ScheduleImportResult> Parse(
        string ics, string from = "2026-11-01", string until = "2026-12-31", int capacity = 10, string? defaultDiscipline = null,
        IDisciplineTaxonomyReader? taxonomy = null)
    {
        var handler = new ParseScheduleIcsHandler(new FakeHallRepository(), taxonomy ?? new FakeDisciplineTaxonomyReader());
        return await handler.HandleAsync(
            new ParseScheduleIcsCommand(Tenant, ics, Kyiv, DateOnly.Parse(from), DateOnly.Parse(until), capacity, defaultDiscipline),
            CancellationToken.None);
    }

    [Fact]
    public async Task NotACalendar_IsOneVisibleFailedRow()
    {
        var result = await Parse("a,b,c\n1,2,3");

        var row = Assert.Single(result.Rows);
        Assert.Equal(DomainErrorCodes.Schedule.IcsNotACalendar, row.ParseError);
    }

    [Fact]
    public async Task UtcEvent_IsConvertedToTheStudiosWallClock()
    {
        // 17:00 UTC on 2026-11-13 is 19:00 in Kyiv (UTC+2 after the October change).
        var ics = Calendar(Event("a@x", "Hatha", "DTSTART:20261113T170000Z", "DTEND:20261113T180000Z", "DESCRIPTION:Bring a mat\\, please"));

        var draft = Assert.Single((await Parse(ics)).Rows).Draft!;

        Assert.Equal(new DateOnly(2026, 11, 13), draft.Date);
        Assert.Equal(new TimeOnly(19, 0), draft.StartTime);
        Assert.Equal(new TimeOnly(20, 0), draft.EndTime);
        Assert.Equal(10, draft.Capacity);
        Assert.Equal("Bring a mat, please", draft.Description);
    }

    [Fact]
    public async Task EventInAnotherZone_IsConvertedToTheStudiosWallClock()
    {
        var ics = Calendar(Event("a@x", "Hatha", "DTSTART;TZID=Europe/London:20261113T170000", "DURATION:PT1H30M"));

        var draft = Assert.Single((await Parse(ics)).Rows).Draft!;

        Assert.Equal(new TimeOnly(19, 0), draft.StartTime);
        Assert.Equal(new TimeOnly(20, 30), draft.EndTime);
    }

    [Fact]
    public async Task FloatingEvent_IsReadInTheStudiosOwnZone()
    {
        var ics = Calendar(Event("a@x", "Hatha", "DTSTART:20261113T190000", "DTEND:20261113T200000"));

        var draft = Assert.Single((await Parse(ics)).Rows).Draft!;

        Assert.Equal(new TimeOnly(19, 0), draft.StartTime);
    }

    [Fact]
    public async Task WeeklySeries_ExpandsByDayWithinTheWindow_AndCountIncludesOccurrencesBeforeIt()
    {
        // Mondays and Thursdays from 2026-10-26, COUNT=6: 26.10, 29.10, 2.11, 5.11, 9.11, 12.11. The window starts 2026-11-01,
        // so the first two are used up by COUNT but are not rows.
        var ics = Calendar(Event("s@x", "Vinyasa", "DTSTART;TZID=Europe/Kyiv:20261026T190000", "DTEND;TZID=Europe/Kyiv:20261026T200000",
            "RRULE:FREQ=WEEKLY;BYDAY=MO,TH;COUNT=6"));

        var result = await Parse(ics);

        Assert.Equal(
            [new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 9), new DateOnly(2026, 11, 12)],
            result.Rows.Select(r => r.Draft!.Date).ToArray());
        Assert.Equal([1, 2, 3, 4], result.Rows.Select(r => r.Row.RowNumber).ToArray());
    }

    [Fact]
    public async Task WeeklySeries_KeepsItsWallClockHourAcrossTheAutumnDstChange()
    {
        // Kyiv leaves summer time on 2026-10-25. A class at 19:00 local stays 19:00 on both sides of it.
        var ics = Calendar(Event("s@x", "Vinyasa", "DTSTART;TZID=Europe/Kyiv:20261019T190000", "DTEND;TZID=Europe/Kyiv:20261019T200000",
            "RRULE:FREQ=WEEKLY;COUNT=3"));

        var result = await Parse(ics, from: "2026-10-01", until: "2026-12-31");

        Assert.All(result.Rows, r => Assert.Equal(new TimeOnly(19, 0), r.Draft!.StartTime));
        Assert.Equal(3, result.ParsedCount);
    }

    [Fact]
    public async Task WeeklySeries_RespectsUntilAndInterval()
    {
        var ics = Calendar(Event("s@x", "Vinyasa", "DTSTART;TZID=Europe/Kyiv:20261102T190000", "DTEND;TZID=Europe/Kyiv:20261102T200000",
            "RRULE:FREQ=WEEKLY;INTERVAL=2;UNTIL=20261130T235959Z"));

        var dates = (await Parse(ics)).Rows.Select(r => r.Draft!.Date).ToArray();

        Assert.Equal([new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 30)], dates);
    }

    [Fact]
    public async Task ExcludedDate_RemovesThatOccurrenceOnly()
    {
        var ics = Calendar(Event("s@x", "Vinyasa", "DTSTART;TZID=Europe/Kyiv:20261102T190000", "DTEND;TZID=Europe/Kyiv:20261102T200000",
            "RRULE:FREQ=WEEKLY;COUNT=3", "EXDATE;TZID=Europe/Kyiv:20261109T190000"));

        var dates = (await Parse(ics)).Rows.Select(r => r.Draft!.Date).ToArray();

        Assert.Equal([new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 16)], dates);
    }

    [Fact]
    public async Task MovedInstance_ReplacesItsOriginal_AndCancelledInstanceIsDropped()
    {
        var ics = Calendar(
            Event("s@x", "Vinyasa", "DTSTART;TZID=Europe/Kyiv:20261102T190000", "DTEND;TZID=Europe/Kyiv:20261102T200000", "RRULE:FREQ=WEEKLY;COUNT=3"),
            Event("s@x", "Vinyasa (moved)", "RECURRENCE-ID;TZID=Europe/Kyiv:20261109T190000", "DTSTART;TZID=Europe/Kyiv:20261110T180000", "DTEND;TZID=Europe/Kyiv:20261110T190000"),
            Event("s@x", "Vinyasa", "RECURRENCE-ID;TZID=Europe/Kyiv:20261116T190000", "DTSTART;TZID=Europe/Kyiv:20261116T190000", "DTEND;TZID=Europe/Kyiv:20261116T200000", "STATUS:CANCELLED"));

        var drafts = (await Parse(ics)).Rows.Select(r => r.Draft!).ToArray();

        Assert.Equal(2, drafts.Length);
        Assert.Equal(new DateOnly(2026, 11, 2), drafts[0].Date);
        Assert.Equal("Vinyasa (moved)", drafts[1].Title);
        Assert.Equal(new DateOnly(2026, 11, 10), drafts[1].Date);
        Assert.Equal(new TimeOnly(18, 0), drafts[1].StartTime);
    }

    [Fact]
    public async Task AllDayEvent_IsAVisibleFailure_NotADraft()
    {
        var ics = Calendar(Event("a@x", "Retreat", "DTSTART;VALUE=DATE:20261113", "DTEND;VALUE=DATE:20261114"));

        var row = Assert.Single((await Parse(ics)).Rows);

        Assert.Equal(DomainErrorCodes.Schedule.IcsAllDayEvent, row.ParseError);
    }

    [Fact]
    public async Task UnsupportedRecurrence_IsOneVisibleFailureForTheSeries()
    {
        var ics = Calendar(Event("s@x", "Monthly", "DTSTART;TZID=Europe/Kyiv:20261102T190000", "DTEND;TZID=Europe/Kyiv:20261102T200000", "RRULE:FREQ=MONTHLY;BYDAY=1MO"));

        var row = Assert.Single((await Parse(ics)).Rows);

        Assert.Equal(DomainErrorCodes.Schedule.IcsRecurrenceUnsupported, row.ParseError);
    }

    [Fact]
    public async Task UnknownTimeZone_IsAVisibleFailure()
    {
        var ics = Calendar(Event("a@x", "Hatha", "DTSTART;TZID=Mars/Olympus:20261113T190000", "DTEND;TZID=Mars/Olympus:20261113T200000"));

        var row = Assert.Single((await Parse(ics)).Rows);

        Assert.Equal(DomainErrorCodes.Schedule.IcsTimeZoneUnknown, row.ParseError);
    }

    [Fact]
    public async Task EventOutsideTheWindow_IsNotARow()
    {
        var ics = Calendar(Event("a@x", "Hatha", "DTSTART:20270113T170000Z", "DTEND:20270113T180000Z"));

        Assert.Empty((await Parse(ics)).Rows);
    }

    [Fact]
    public async Task CancelledEvent_IsNotARow()
    {
        var ics = Calendar(Event("a@x", "Hatha", "DTSTART:20261113T170000Z", "DTEND:20261113T180000Z", "STATUS:CANCELLED"));

        Assert.Empty((await Parse(ics)).Rows);
    }

    [Fact]
    public async Task TitleThatIsNotADiscipline_UsesTheDefault_OrFailsWhenThereIsNone()
    {
        var ics = Calendar(Event("a@x", "Ранкова практика з Оленою", "DTSTART:20261113T170000Z", "DTEND:20261113T180000Z"));
        var taxonomy = new KnownDisciplines("Hatha");

        var withDefault = Assert.Single((await Parse(ics, defaultDiscipline: "Hatha", taxonomy: taxonomy)).Rows);
        var without = Assert.Single((await Parse(ics, taxonomy: taxonomy)).Rows);

        Assert.Equal("Hatha", withDefault.Draft!.Discipline);
        Assert.Equal("Ранкова практика з Оленою", withDefault.Draft.Title);
        Assert.Equal(DomainErrorCodes.Schedule.ImportDisciplineUnknown, without.ParseError);
    }

    [Fact]
    public async Task TitleThatIsAKnownDiscipline_KeepsIt()
    {
        var ics = Calendar(Event("a@x", "Hatha", "DTSTART:20261113T170000Z", "DTEND:20261113T180000Z"));

        var draft = Assert.Single((await Parse(ics, defaultDiscipline: "Vinyasa", taxonomy: new KnownDisciplines("Hatha", "Vinyasa"))).Rows).Draft!;

        Assert.Equal("Hatha", draft.Discipline);
    }

    [Fact]
    public async Task TitleThatIsTheUkrainianNameOfADiscipline_ResolvesToItsTaxonomyName()
    {
        var ics = Calendar(Event("a@x", "Віньяса", "DTSTART:20261113T170000Z", "DTEND:20261113T180000Z"));

        var draft = Assert.Single((await Parse(ics, taxonomy: new KnownDisciplines(("vinyasa", "Віньяса")))).Rows).Draft!;

        Assert.Equal("vinyasa", draft.Discipline);
        Assert.Equal("Віньяса", draft.Title);
    }

    [Fact]
    public async Task FoldedLines_AreUnfolded()
    {
        var ics = Calendar(Event("a@x", "Long title that the exporting app folds", "DTSTART:20261113T170000Z", "DTEND:20261113T180000Z",
            "DESCRIPTION:first part of the descript", " ion continues here"));

        var draft = Assert.Single((await Parse(ics)).Rows).Draft!;

        Assert.Equal("first part of the description continues here", draft.Description);
    }

    [Fact]
    public async Task ADailySeriesBeyondTheCap_StopsWithOneVisibleRowAndNoSilentTruncation()
    {
        var ics = Calendar(Event("d@x", "Hatha", "DTSTART:20260101T170000Z", "DTEND:20260101T180000Z", "RRULE:FREQ=DAILY"));

        var result = await Parse(ics, from: "2026-01-01", until: "2027-12-31");

        Assert.Equal(ParseScheduleIcsHandler.MaxRows + 1, result.Rows.Count);
        Assert.Equal(DomainErrorCodes.Schedule.IcsTooManyOccurrences, result.Rows[^1].ParseError);
        Assert.Equal(ParseScheduleIcsHandler.MaxRows, result.ParsedCount);
    }

    private sealed class KnownDisciplines : IDisciplineTaxonomyReader
    {
        private readonly List<(string Name, string? NameUk)> _entries;

        public KnownDisciplines(params string[] names) => _entries = [.. names.Select(n => (n, (string?)null))];

        public KnownDisciplines(params (string Name, string NameUk)[] entries) => _entries = [.. entries.Select(e => (e.Name, (string?)e.NameUk))];

        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "Wood";
            return _entries.Any(e => string.Equals(e.Name, disciplineName, StringComparison.OrdinalIgnoreCase));
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [.. _entries.Select(e => new DisciplineTaxonomyEntry(e.Name, "Wood", e.NameUk))];
    }
}
