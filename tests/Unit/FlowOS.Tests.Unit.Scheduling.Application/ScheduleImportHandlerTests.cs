using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class ScheduleImportHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateOnly FutureDate = DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(30));

    private static string Row(string date) => $"Morning Flow\t{date}\t19:00\t20:00\t10\tHatha";

    // ── ParseScheduleImportHandler ───────────────────────────────────────

    [Fact]
    public async Task Parse_TabDelimitedRow_ParsesIntoDraft()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());

        var result = await handler.HandleAsync(
            new ParseScheduleImportCommand(Tenant, Row(FutureDate.ToString("yyyy-MM-dd"))), CancellationToken.None);

        var draft = Assert.Single(result.Rows).Draft;
        Assert.NotNull(draft);
        Assert.Equal("Morning Flow", draft.Title);
        Assert.Equal(new TimeOnly(19, 0), draft.StartTime);
        Assert.Equal(new TimeOnly(20, 0), draft.EndTime);
        Assert.Equal(10, draft.Capacity);
        Assert.Equal("Hatha", draft.Discipline);
        Assert.Equal(1, result.ParsedCount);
        Assert.Equal(0, result.FailedCount);
    }

    [Fact]
    public async Task Parse_CsvWithHeaderRow_SkipsHeaderWithoutCountingItAsFailed()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = $"Title,Date,Start,End,Capacity,Discipline\nMorning Flow,{FutureDate:yyyy-MM-dd},19:00,20:00,10,Hatha";

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        // Peer review, #4335 PR #4339 — the header row must still appear in Rows (never dropped from
        // the result set), just excluded from Parsed/Failed counts.
        Assert.Equal(2, result.Rows.Count);
        Assert.True(result.Rows[0].IsSkippedHeader);
        Assert.Equal(1, result.ParsedCount);
        Assert.Equal(0, result.FailedCount);
    }

    // Peer review, #4335 PR #4339 — the header heuristic (row 1, unparseable time AND capacity) can
    // misfire on a genuinely malformed first DATA row. It must never vanish: it stays visible as a
    // skipped-header entry the host can still see and correct, rather than disappearing untracked.
    [Fact]
    public async Task Parse_FirstDataRowLooksLikeHeader_StaysVisibleRatherThanVanishing()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        // A real class row with typos in BOTH the time and capacity columns — matches LooksLikeHeader's
        // "row 1, time unparseable AND capacity unparseable" test.
        var input = $"Morning Flow\t{FutureDate:yyyy-MM-dd}\tnot-a-time\t20:00\tnot-a-number\tHatha";

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        var row = Assert.Single(result.Rows);
        Assert.True(row.IsSkippedHeader);
        Assert.Equal("Morning Flow\t" + FutureDate.ToString("yyyy-MM-dd") + "\tnot-a-time\t20:00\tnot-a-number\tHatha", row.Row.RawText);
    }

    [Fact]
    public async Task Parse_MultipleRows_EachRowNumberedInOrder()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = string.Join('\n', Row(FutureDate.ToString("yyyy-MM-dd")), Row(FutureDate.AddDays(1).ToString("yyyy-MM-dd")));

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        Assert.Equal(2, result.Rows.Count);
        Assert.Equal(1, result.Rows[0].Row.RowNumber);
        Assert.Equal(2, result.Rows[1].Row.RowNumber);
    }

    [Fact]
    public async Task Parse_TooFewColumns_FailsWithoutDroppingTheRow()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());

        var result = await handler.HandleAsync(
            new ParseScheduleImportCommand(Tenant, "Morning Flow\t19:00\t20:00"), CancellationToken.None);

        var row = Assert.Single(result.Rows);
        Assert.Null(row.Draft);
        Assert.Equal("schedule.import.row_too_few_columns", row.ParseError);
        Assert.Equal("Morning Flow\t19:00\t20:00", row.Row.RawText);
    }

    [Fact]
    public async Task Parse_UnparseableTime_FailsRowWithClearError()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = $"Morning Flow\t{FutureDate:yyyy-MM-dd}\tnot-a-time\t20:00\t10\tHatha";

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        Assert.Equal("schedule.import.start_time_unparseable", Assert.Single(result.Rows).ParseError);
    }

    [Fact]
    public async Task Parse_EndBeforeStart_Fails()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = $"Morning Flow\t{FutureDate:yyyy-MM-dd}\t20:00\t19:00\t10\tHatha";

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        Assert.Equal("schedule.import.time_range_invalid", Assert.Single(result.Rows).ParseError);
    }

    [Fact]
    public async Task Parse_ZeroCapacity_Fails()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = $"Morning Flow\t{FutureDate:yyyy-MM-dd}\t19:00\t20:00\t0\tHatha";

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        Assert.Equal("schedule.import.capacity_invalid", Assert.Single(result.Rows).ParseError);
    }

    [Fact]
    public async Task Parse_UnknownDiscipline_FailsAtParseTimeNotOnlyAtConfirm()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new RejectingDisciplineTaxonomyReader());

        var result = await handler.HandleAsync(
            new ParseScheduleImportCommand(Tenant, Row(FutureDate.ToString("yyyy-MM-dd"))), CancellationToken.None);

        Assert.Equal("schedule.import.discipline_unknown", Assert.Single(result.Rows).ParseError);
    }

    [Fact]
    public async Task Parse_MixOfGoodAndBadRows_ReportsEachIndependently()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = string.Join('\n',
            Row(FutureDate.ToString("yyyy-MM-dd")),
            "Broken Row\tnot-a-date\t19:00\t20:00\t10\tHatha",
            Row(FutureDate.AddDays(1).ToString("yyyy-MM-dd")));

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        Assert.Equal(3, result.Rows.Count);
        Assert.Equal(2, result.ParsedCount);
        Assert.Equal(1, result.FailedCount);
        Assert.Equal("schedule.import.date_unparseable", result.Rows[1].ParseError);
    }

    [Fact]
    public async Task Parse_KnownHallName_ResolvesToHallId()
    {
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var handler = new ParseScheduleImportHandler(halls, new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = $"Morning Flow\t{FutureDate:yyyy-MM-dd}\t19:00\t20:00\t10\tHatha\tStudio A";

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        var draft = Assert.Single(result.Rows).Draft;
        Assert.NotNull(draft);
        Assert.Equal(hall.Id, draft.HallId);
        Assert.Null(draft.UnmatchedHallName);
    }

    [Fact]
    public async Task Parse_UnknownHallName_CarriesRawNameRatherThanFailingTheRow()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = $"Morning Flow\t{FutureDate:yyyy-MM-dd}\t19:00\t20:00\t10\tHatha\tSome Random Room";

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        var draft = Assert.Single(result.Rows).Draft;
        Assert.NotNull(draft);
        Assert.Null(draft.HallId);
        Assert.Equal("Some Random Room", draft.UnmatchedHallName);
    }

    [Fact]
    public async Task Parse_PriceInUah_ConvertsToKopecks()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = $"Morning Flow\t{FutureDate:yyyy-MM-dd}\t19:00\t20:00\t10\tHatha\t\t\t250";

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        Assert.Equal(25000, Assert.Single(result.Rows).Draft?.PriceKopecks);
    }

    // Peer review, #4335 PR #4339 — "350,00" (comma decimal separator, the ordinary way a price gets
    // typed here) must mean 350.00 UAH = 35000 kopecks, NOT 35000 UAH = 3,500,000 kopecks.
    // NumberStyles.Number's AllowThousands previously read the comma as a thousands separator (.NET
    // does not validate group sizes), silently multiplying the price by 100 — and a bare "250" (used
    // above) can never expose this, since both interpretations agree on it.
    [Fact]
    public async Task Parse_PriceWithCommaDecimalSeparator_MeansTheDecimalValueNotThousands()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = $"Morning Flow\t{FutureDate:yyyy-MM-dd}\t19:00\t20:00\t10\tHatha\t\t\t350,00";

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        Assert.Equal(35000, Assert.Single(result.Rows).Draft?.PriceKopecks);
    }

    [Fact]
    public async Task Parse_PriceWithAmbiguousMultipleSeparators_FailsRowRatherThanGuessing()
    {
        var handler = new ParseScheduleImportHandler(new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakeDisciplineTaxonomyReader());
        var input = $"Morning Flow\t{FutureDate:yyyy-MM-dd}\t19:00\t20:00\t10\tHatha\t\t\t1,500.00";

        var result = await handler.HandleAsync(new ParseScheduleImportCommand(Tenant, input), CancellationToken.None);

        Assert.Equal("schedule.import.price_unparseable", Assert.Single(result.Rows).ParseError);
    }

    // ── ConfirmScheduleImportHandler ─────────────────────────────────────

    // #4338 — per-row independence has to hold for EVERY failure, not only InvalidOperationException.
    // The loop used to catch that one type, so a storage failure on row 2 of 3 escaped the handler with
    // row 1 already committed and NO record of which rows those were: the caller could report only a
    // generic failure, and re-running hit the overlap guard on the rows that had silently succeeded.
    [Fact]
    public async Task Confirm_ARowThatFailsForANonDomainReason_DoesNotStopItsSiblings()
    {
        // Not an InvalidOperationException on purpose: a storage failure is exactly the shape the old
        // catch could not see. Never a domain error dressed up as one.
        var repo = new FakeScheduleSlotRepository { AddFailure = n => n == 2 ? new TimeoutException("storage timed out") : null };
        var handler = new ConfirmScheduleImportHandler(
            new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository()));

        var now = DateTimeOffset.UtcNow.AddDays(30);
        var rows = new[]
        {
            new ScheduleImportConfirmRow(1, new CreateScheduleSlotCommand(Tenant, "A", now, now.AddHours(1), 10, "Hatha")),
            new ScheduleImportConfirmRow(2, new CreateScheduleSlotCommand(Tenant, "B", now.AddDays(1), now.AddDays(1).AddHours(1), 10, "Hatha")),
            new ScheduleImportConfirmRow(3, new CreateScheduleSlotCommand(Tenant, "C", now.AddDays(2), now.AddDays(2).AddHours(1), 10, "Hatha")),
        };

        var results = await handler.HandleAsync(new ConfirmScheduleImportCommand(rows), CancellationToken.None);

        Assert.Equal(3, results.Count);
        Assert.NotNull(results[0].Created);
        Assert.Equal(DomainErrorCodes.Schedule.ImportRowNotCreated, results[1].Error);
        Assert.NotNull(results[2].Created);
    }

    // Cancellation is the CALLER giving up, not a row failing — it must still propagate, or a cancelled
    // import quietly reports every remaining row as a per-row failure and looks like a data problem.
    [Fact]
    public async Task Confirm_Cancellation_IsNotSwallowedAsARowFailure()
    {
        var repo = new FakeScheduleSlotRepository { AddFailure = n => n == 2 ? new OperationCanceledException() : null };
        var handler = new ConfirmScheduleImportHandler(
            new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository()));

        var now = DateTimeOffset.UtcNow.AddDays(30);
        var rows = new[]
        {
            new ScheduleImportConfirmRow(1, new CreateScheduleSlotCommand(Tenant, "A", now, now.AddHours(1), 10, "Hatha")),
            new ScheduleImportConfirmRow(2, new CreateScheduleSlotCommand(Tenant, "B", now.AddDays(1), now.AddDays(1).AddHours(1), 10, "Hatha")),
        };

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => handler.HandleAsync(new ConfirmScheduleImportCommand(rows), CancellationToken.None));
    }

    [Fact]
    public async Task Confirm_ValidRows_CreatesEachSlot()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new ConfirmScheduleImportHandler(
            new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository()));

        var now = DateTimeOffset.UtcNow.AddDays(30);
        var rows = new[]
        {
            new ScheduleImportConfirmRow(1, new CreateScheduleSlotCommand(Tenant, "A", now, now.AddHours(1), 10, "Hatha")),
            new ScheduleImportConfirmRow(2, new CreateScheduleSlotCommand(Tenant, "B", now.AddDays(1), now.AddDays(1).AddHours(1), 10, "Hatha")),
        };

        var results = await handler.HandleAsync(new ConfirmScheduleImportCommand(rows), CancellationToken.None);

        Assert.Equal(2, results.Count);
        Assert.All(results, r => Assert.NotNull(r.Created));
    }

    [Fact]
    public async Task Confirm_OneRowFails_SiblingsStillCreated()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new ConfirmScheduleImportHandler(
            new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository()));

        var now = DateTimeOffset.UtcNow.AddDays(30);
        var rows = new[]
        {
            new ScheduleImportConfirmRow(1, new CreateScheduleSlotCommand(Tenant, "Good", now, now.AddHours(1), 10, "Hatha")),
            // Zero capacity — refused by ScheduleSlot.CreateCore.
            new ScheduleImportConfirmRow(2, new CreateScheduleSlotCommand(Tenant, "Bad", now.AddDays(1), now.AddDays(1).AddHours(1), 0, "Hatha")),
            new ScheduleImportConfirmRow(3, new CreateScheduleSlotCommand(Tenant, "AlsoGood", now.AddDays(2), now.AddDays(2).AddHours(1), 10, "Hatha")),
        };

        var results = await handler.HandleAsync(new ConfirmScheduleImportCommand(rows), CancellationToken.None);

        Assert.Equal(3, results.Count);
        Assert.NotNull(results[0].Created);
        Assert.Null(results[1].Created);
        Assert.NotNull(results[1].Error);
        Assert.NotNull(results[2].Created);
    }

    [Fact]
    public async Task Confirm_FailedRow_ReportsRowNumberAndDomainErrorKey()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new ConfirmScheduleImportHandler(
            new CreateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository()));

        var now = DateTimeOffset.UtcNow.AddDays(30);
        var rows = new[]
        {
            new ScheduleImportConfirmRow(7, new CreateScheduleSlotCommand(Tenant, "NoHall", now, now.AddHours(1), 10, "Hatha")),
        };

        var results = await handler.HandleAsync(new ConfirmScheduleImportCommand(rows), CancellationToken.None);

        var result = Assert.Single(results);
        Assert.Equal(7, result.RowNumber);
        Assert.Equal("schedule.studio_has_no_space", result.Error);
    }

    private static async Task<FakeHallRepository> SeededHallsAsync()
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Tenant, "Default Studio Space", 100), CancellationToken.None);
        return halls;
    }
}
