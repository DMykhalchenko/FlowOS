// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using AngleSharp.Dom;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #4338 — the paste/CSV schedule import wizard. Canon: docs/ui/pages/admin/schedule/import/spec.md.
/// The assertions here are the spec's load-bearing promises, not its rendering: every input line reaches
/// the screen, a named-but-unmatched hall is never guessed at, a row with no instructor is never created,
/// and the wall-clock the parser emits becomes a true instant exactly once.
/// </summary>
public sealed class ImportSchedulePageTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly Guid DefaultHallId = Guid.NewGuid();
    private static readonly Guid OtherHallId = Guid.NewGuid();
    private static readonly Guid InstructorId = Guid.NewGuid();

    private readonly FakeScheduleImportClient _schedule = new();
    private readonly FakeInstructorClient _instructors = new();

    public ImportSchedulePageTests()
    {
        var practitioners = Substitute.For<IPractitionerClient>();
        practitioners.GetDisciplineTaxonomy().Returns([new DisciplineTaxonomyEntry("hatha", "Fire")]);

        Services.AddSingleton<IScheduleAdminClient>(_schedule);
        Services.AddSingleton<IStudioInstructorClient>(_instructors);
        Services.AddSingleton(practitioners);
    }

    [Fact]
    public void PasteStep_StatesTheColumnOrder_BecauseTheParserNeverAsksForIt()
    {
        var cut = RenderPage();

        // Without this the surface is unusable: the parser has a fixed v1 column order and no
        // header-mapping UI, so the order is not discoverable from anywhere else on the page.
        Assert.Contains("Title · Date · Start · End · Capacity · Discipline", cut.Markup);
        Assert.NotNull(cut.Find("textarea[name=import-raw]"));
    }

    [Fact]
    public void PasteStep_LiveCard_ExplainsTheTableFirst_ThenCountsWhatWasRecognised_WithoutAnyKeyPressed()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Success(new ScheduleImportRow(1, "ok"), Draft()),
            ScheduleImportRowResult.Failure(new ScheduleImportRow(2, "broken row"), "schedule.import.date_unparseable"),
        ]);

        var cut = RenderPage();
        Assert.Contains("How to prepare the table", cut.Find(".flow-create-summary").TextContent);

        cut.Find("textarea[name=import-raw]").Change("anything — the fake parser ignores it");

        var card = cut.Find(".flow-create-summary").TextContent;
        Assert.Contains("Recognised 1 class", card);
        Assert.Contains("1 row with an error", card);
        Assert.Contains("Row 2", card);
        Assert.DoesNotContain("schedule.import.date_unparseable", card);
        Assert.Empty(cut.FindAll(".imp-row"));
    }

    // ── Google v2 G1 (#10255): the .ics source, board ImportSchedIcs ────────────────────────────────

    private const string IcsText = "BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n";

    private void UploadIcs(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string name = "calendar.ics")
    {
        cut.Find("button[name=import-tab-calendar]").Click();
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(IcsText, name));
    }

    [Fact]
    public void CalendarTab_OffersTheFile_AndNotTheCsvTemplate()
    {
        var cut = RenderPage();

        cut.Find("button[name=import-tab-calendar]").Click();

        Assert.NotNull(cut.FindComponent<InputFile>());
        Assert.Empty(cut.FindAll("a.imp-template"));
        Assert.Empty(cut.FindAll("textarea[name=import-raw]"));
    }

    [Fact]
    public void CalendarFile_IsReadStraightIntoTheReview_WithTheStudiosZoneAndTheDefaults()
    {
        _schedule.NextIcsParse = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Success(new ScheduleImportRow(1, "Hatha · 2026-11-13 19:00"), Draft(hall: DefaultHallId, instructor: InstructorId)),
            ScheduleImportRowResult.Failure(new ScheduleImportRow(2, "Retreat · 2026-11-14 00:00"), "schedule.import.ics_all_day_event"),
        ]);
        var cut = RenderPage();

        UploadIcs(cut);

        var parse = Assert.Single(_schedule.IcsParses);
        Assert.Equal(IcsText, parse.Text);
        Assert.Equal(StudioZoneId, parse.ZoneId);
        Assert.Equal(parse.From.AddDays(28), parse.Until);
        Assert.Equal(10, parse.Capacity);
        Assert.Null(parse.Discipline);
        Assert.Contains("calendar.ics · Google Calendar", cut.Find(".imp-pasted").TextContent);
        Assert.Contains("2 events", cut.Find(".imp-pasted").TextContent);
        Assert.Contains("Retreat", cut.Markup);
    }

    [Fact]
    public async Task CalendarReview_ChangingTheSeats_ReadsTheSameFileAgainWithThem()
    {
        _schedule.NextIcsParse = new ScheduleImportResult([ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(hall: DefaultHallId, instructor: InstructorId))]);
        var cut = RenderPage();
        UploadIcs(cut);

        _schedule.NextIcsParse = new ScheduleImportResult([ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(hall: DefaultHallId, instructor: InstructorId))]);
        await cut.InvokeAsync(() => cut.FindComponents<OptionPicker<string>>().First(c => c.Instance.Name == "import-ics-seats").Instance.ValueChanged.InvokeAsync("15"));

        Assert.Equal(2, _schedule.IcsParses.Count);
        Assert.Equal(15, _schedule.IcsParses[1].Capacity);
        Assert.Equal(IcsText, _schedule.IcsParses[1].Text);
    }

    [Fact]
    public void CalendarReview_BackReturnsToTheCalendarTab_NotToTheTextField()
    {
        _schedule.NextIcsParse = new ScheduleImportResult([ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(hall: DefaultHallId, instructor: InstructorId))]);
        var cut = RenderPage();
        UploadIcs(cut);

        cut.Find("button.imp-back").Click();

        Assert.NotNull(cut.FindComponent<InputFile>());
        Assert.Empty(cut.FindAll("textarea[name=import-raw]"));
    }

    private static string StudioZoneId => FlowOS.Modules.Platform.Domain.Tenants.Tenant.DefaultTimeZoneId;

    [Fact]
    public void PasteStep_OffersTheTemplateAsADownload_WhoseHeaderIsTheParserColumnOrder()
    {
        var cut = RenderPage();

        var link = cut.Find("a.imp-template");
        Assert.Equal(ScheduleImportTemplate.FileName, link.GetAttribute("download"));

        var href = link.GetAttribute("href")!;
        const string prefix = "data:text/csv;charset=utf-8;base64,";
        Assert.StartsWith(prefix, href);
        var text = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(href[prefix.Length..]));
        var lines = text.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(2, lines.Length);
        Assert.Equal("Title;Date;Start;End;Capacity;Discipline;Hall;Instructor;Price;Description", lines[0]);
    }

    [Fact]
    public async Task Template_FilledInFromTheDownload_ParsesWithoutAColumnError()
    {
        var halls = Substitute.For<IHallRepository>();
        halls.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(new List<Hall>());
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(new List<StudioInstructor>());
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.TryGetElement("hatha", out Arg.Any<string>()!).Returns(call =>
        {
            call[1] = "Fire";
            return true;
        });

        var csv = ScheduleImportTemplate.Build(
            "Title · Date · Start · End · Capacity · Discipline", "Hall · Instructor · Price · Description",
            "Morning hatha · 02.09.2026 · 08:00 · 09:30 · 12 · hatha · Sakura · Margo · 350");

        var result = await new ParseScheduleImportHandler(halls, instructors, taxonomy)
            .HandleAsync(new ParseScheduleImportCommand(new TenantId(TenantGuid), csv), CancellationToken.None);

        Assert.Equal(2, result.Rows.Count);
        Assert.True(result.Rows[0].IsSkippedHeader);
        Assert.NotNull(result.Rows[1].Draft);
    }

    [Fact]
    public void Review_RendersARowForEveryInputLine_IncludingTheOnesThatDidNotParse()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.SkippedHeader(new ScheduleImportRow(1, "Title\tDate")),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "ok"), Draft()),
            ScheduleImportRowResult.Failure(new ScheduleImportRow(3, "broken row"), "schedule.import.date_unparseable"),
        ]);

        var cut = RenderPage();
        Parse(cut);

        // Three lines in, three rows out. A row that vanishes between paste and review is the defect
        // the parser's own design exists to prevent; this surface is where it would be reintroduced.
        Assert.Equal(3, cut.FindAll(".imp-row").Count);
    }

    [Fact]
    public void Review_SkippedHeaderRow_IsShownWithItsRemedy_NotSilentlyDropped()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.SkippedHeader(new ScheduleImportRow(1, "Title\tDate"))]);

        var cut = RenderPage();
        Parse(cut);

        // Peer review on #4339: the heuristic can be wrong about a genuinely malformed FIRST data row.
        // Rendering it as absent — or as an ordinary failure — puts that row back out of sight.
        Assert.Single(cut.FindAll(".imp-row-skipped"));
        Assert.Contains("go back and add a row of column names", cut.Markup);
    }

    [Fact]
    public void Review_FailedRow_ShowsASentence_NeverTheRawErrorCode()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Failure(new ScheduleImportRow(1, "x"), "schedule.import.date_unparseable")]);

        var cut = RenderPage();
        Parse(cut);

        Assert.Contains("Could not read the date", cut.Markup);
        Assert.DoesNotContain("schedule.import.date_unparseable", cut.Markup);
    }

    [Fact]
    public void Review_HallNamedButUnmatched_IsNeverDefaulted_AndTheRowIsNotConfirmable()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(unmatchedHall: "Bamboo", instructor: InstructorId))]);

        var cut = RenderPage();
        Parse(cut);

        // The parser refused to guess which room the host meant; the UI must not undo that refusal by
        // quietly substituting the studio's first hall.
        Assert.Contains("Hall not found: «Bamboo»", cut.Markup);
        Assert.Equal("Create 0", DockSaveLabel(cut));
    }

    [Fact]
    public void Review_NoHallNamedAtAll_TakesTheStudiosDefaultSpace_AndSaysWhichOne()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(instructor: InstructorId))]);

        var cut = RenderPage();
        Parse(cut);

        // Same courtesy the manual create form extends (#2825) — and it is visible, not implicit.
        Assert.Contains("Sakura", cut.Markup);
        Assert.Equal("Create 1", DockSaveLabel(cut));
    }

    [Fact]
    public void Review_RowWithNoInstructor_IsNotCreated_BecauseATeacherlessClassIsInvisibleInTheApp()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft())]);

        var cut = RenderPage();
        Parse(cut);

        // «Студія» and «Розклад» both filter on InstructorId.HasValue, so importing a teacherless class
        // creates a class nobody can see — a successful-looking silent failure (#2532).
        Assert.Equal("Create 0", DockSaveLabel(cut));
        Assert.Contains("1 of 1 rows will not be created", cut.Markup);
    }

    [Fact]
    public void Review_DefaultInstructor_FillsOnlyTheRowsThatHaveNone()
    {
        var alreadyResolved = Guid.NewGuid();
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Success(new ScheduleImportRow(1, "a"), Draft()),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "b"), Draft(instructor: alreadyResolved)),
        ]);

        var cut = RenderPage();
        Parse(cut);
        ChooseDefaultInstructor(cut);

        Assert.Equal("Create 2", DockSaveLabel(cut));

        Confirm(cut);

        // The row the parser already resolved keeps ITS instructor — a batch default fills gaps, it does
        // not overwrite what was read from the table.
        Assert.Equal(
            [InstructorId, alreadyResolved],
            _schedule.Confirmed.Select(r => r.Command.InstructorId!.Value.Value).ToArray());
    }

    [Fact]
    public void Confirm_ConvertsTheParsersWallClockToATrueInstant_Once()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(instructor: InstructorId))]);

        var cut = RenderPage();
        Parse(cut);
        Confirm(cut);

        // 2026-09-02 08:00 Kyiv is 05:00Z (summer, +3). The Application layer never resolves a zone — if
        // this page forgets to, every imported class lands hours off, and #3058/#3750 are back in bulk.
        var command = Assert.Single(_schedule.Confirmed).Command;
        Assert.Equal(new DateTimeOffset(2026, 9, 2, 5, 0, 0, TimeSpan.Zero), command.StartUtc);
        Assert.Equal(new DateTimeOffset(2026, 9, 2, 6, 30, 0, TimeSpan.Zero), command.EndUtc);
    }

    [Fact]
    public void Confirm_CreatesDrafts_AndSaysSo()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(instructor: InstructorId))]);

        var cut = RenderPage();
        Parse(cut);
        Confirm(cut);

        // D52-M5 (#8327) — the import creates drafts on purpose and SAYS so: the notice and the publish key are the
        // two halves that keep #3659's silent draft from coming back.
        Assert.False(Assert.Single(_schedule.Confirmed).Command.OpenForBooking);
        Assert.Contains("Students do not see them yet.", cut.Find(".imp-draftnote").TextContent);
        Assert.Contains("1 draft created", cut.Markup);
        Assert.Contains("Publish all 1", cut.Markup);
    }

    [Fact]
    public void Result_ReportsPerRow_WhenOneRowFailsAtConfirmTime()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Success(new ScheduleImportRow(1, "a"), Draft(instructor: InstructorId)),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "b"), Draft(instructor: InstructorId)),
        ]);
        _schedule.FailRowNumber = 2;

        var cut = RenderPage();
        Parse(cut);
        Confirm(cut);

        Assert.Contains("1 draft created", cut.Markup);
        Assert.Single(cut.FindAll(".imp-row--skipped"));
        Assert.Single(cut.FindAll(".imp-row--ready"));
        Assert.Contains("This hall is already booked by another class at that time", cut.Find(".imp-row--skipped").TextContent);
    }

    // ── the four defects a code review found after the first live run (#4338) ─────────────────────────

    [Fact]
    public void Review_DefaultHall_ActuallyFillsTheRowsThatNamedNoHall()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(instructor: InstructorId))]);

        var cut = RenderPage();
        Parse(cut);

        // Seeded with the studio's first space, visibly, as the manual create form preselects it (#2825).
        // 2 halls always resolves OptionPicker's Auto mode to Inline, so the selection is a chip, not a
        // native select's value.
        Assert.Equal("Sakura", DefaultHallField(cut).QuerySelector(".opt-chip--sel")!.TextContent.Trim());

        PickChip(DefaultHallField(cut), "Bamboo hall");
        Confirm(cut);

        // …and CHANGING it moves the rows. The first version assigned _halls[0] inside ToView instead, so
        // every unnamed row was already non-null, the default control matched nothing and was dead for the
        // common case (the hall column is optional) — while the rows it silently pinned had no visible cause.
        Assert.Equal(OtherHallId, Assert.Single(_schedule.Confirmed).Command.HallId!.Value.Value);
    }

    [Fact]
    public void Review_DefaultHall_DoesNotMoveARowTheHostSetByHand()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Success(new ScheduleImportRow(1, "a"), Draft(instructor: InstructorId)),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "b"), Draft(instructor: InstructorId)),
        ]);

        var cut = RenderPage();
        Parse(cut);

        PickChip(RowOpField(cut, 0, hall: true), "Bamboo hall");          // row 1, by hand
        PickChip(DefaultHallField(cut), "Sakura");

        Confirm(cut);

        // The default moves the row that is only holding a previous default, and leaves the deliberate
        // choice alone. Without the provenance flag one of those two is always wrong.
        Assert.Equal(
            [OtherHallId, DefaultHallId],
            _schedule.Confirmed.Select(r => r.Command.HallId!.Value.Value).ToArray());
    }

    [Fact]
    public void PasteStep_HasThreeTabs_AndTheCsvUploadIsOnlyOnTheSecond()
    {
        var cut = RenderPage();

        Assert.Equal(3, cut.FindAll(".imp-tab").Count);
        Assert.Single(cut.FindAll("textarea[name=import-raw]"));
        Assert.Empty(cut.FindAll(".imp-file"));

        cut.Find("[name=import-tab-file]").Click();

        Assert.Single(cut.FindAll(".imp-file"));
        Assert.Empty(cut.FindAll("textarea[name=import-raw]"));
    }

    [Fact]
    public void Review_GroupsTheRows_SkippedWithAFixKeyAndReadyInCompactRows()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Success(new ScheduleImportRow(1, "a"), Draft(instructor: InstructorId)),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "b"), Draft()),   // no instructor — needs the host
        ]);

        var cut = RenderPage();
        Parse(cut);

        Assert.Single(cut.FindAll(".imp-pasted"));
        Assert.Single(cut.FindAll(".imp-grp--skipped"));
        Assert.Single(cut.FindAll(".imp-row--skipped"));
        Assert.Single(cut.FindAll(".imp-row--ready"));
        Assert.Single(cut.FindAll(".imp-fix"));
        Assert.Empty(cut.FindAll(".imp-picks"));

        cut.Find(".imp-fix").Click();

        Assert.Single(cut.FindAll(".imp-picks"));
    }

    [Fact]
    public void Review_ShowsFiveReadyRows_ThenAMoreLineThatShowsTheRest()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [.. Enumerable.Range(1, 8).Select(i => ScheduleImportRowResult.Success(new ScheduleImportRow(i, "r"), Draft(instructor: InstructorId)))]);

        var cut = RenderPage();
        Parse(cut);

        Assert.Equal(5, cut.FindAll(".imp-row--ready").Count);
        cut.Find("[name=import-more]").Click();
        Assert.Equal(8, cut.FindAll(".imp-row--ready").Count);
        Assert.Empty(cut.FindAll("[name=import-more]"));
    }

    [Fact]
    public void Review_DefaultHall_NeverTouchesARowWhoseTableNamedAHallWeCouldNotMatch()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(unmatchedHall: "Bamboo", instructor: InstructorId))]);

        var cut = RenderPage();
        Parse(cut);

        // A batch default applied here would be the guess the parser deliberately refused to make.
        Assert.Equal("Create 0", DockSaveLabel(cut));
    }

    [Fact]
    public void Review_ARowAlreadyFilled_CanStillBeCorrected()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(instructor: InstructorId))]);

        var cut = RenderPage();
        Parse(cut);

        // The pickers used to disappear the moment a row was filled, so a wrong batch default — or a
        // fuzzy match that landed on the wrong room — could never be undone: re-picking the default is a
        // no-op once no row is empty, and the row's own control was gone.
        Assert.Empty(cut.FindAll(".imp-picks"));
        _ = RowOpField(cut, 0, hall: true);
        Assert.Equal(2, cut.FindAll(".imp-row")[0].QuerySelectorAll(".imp-picks .op-field").Count);

        PickChip(RowOpField(cut, 0, hall: true), "Bamboo hall");
        Confirm(cut);

        Assert.Equal(OtherHallId, Assert.Single(_schedule.Confirmed).Command.HallId!.Value.Value);
    }

    [Fact]
    public void Result_PublishAll_OpensEveryDraft_AndSaysSoInWords()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Success(new ScheduleImportRow(1, "a"), Draft(instructor: InstructorId)),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "b"), Draft(instructor: InstructorId)),
        ]);

        var cut = RenderPage();
        Parse(cut);
        Confirm(cut);
        Confirm(cut);

        Assert.Equal(2, _schedule.Opened.Count);
        Assert.Contains("2 published — students can book now.", cut.Find(".imp-msg").TextContent);
        Assert.Empty(cut.FindAll(".imp-draftnote"));
        Assert.Contains("2 classes published", cut.Markup);
    }

    [Fact]
    public void Result_PublishAll_ADraftThatCannotOpen_StaysADraftWithItsReason()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Success(new ScheduleImportRow(1, "a"), Draft(instructor: InstructorId)),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "b"), Draft(instructor: InstructorId)),
        ]);
        _schedule.FailOpenOnSecond = true;

        var cut = RenderPage();
        Parse(cut);
        Confirm(cut);
        Confirm(cut);

        Assert.Contains("1 of 2 published", cut.Find(".imp-msg").TextContent);
        Assert.Contains("Publish all 1", cut.Markup);
        Assert.Contains("This hall is already booked by another class at that time", cut.Find(".imp-row--ready:last-of-type").TextContent);
    }

    [Fact]
    public void Result_CountsAgainstEveryParsedRow_NotOnlyTheOnesItAttempted()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Success(new ScheduleImportRow(1, "a"), Draft(instructor: InstructorId)),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "b"), Draft()),   // no instructor — never sent
        ]);

        var cut = RenderPage();
        Parse(cut);
        Confirm(cut);

        // A row the host pasted and nothing sent must not vanish into a clean-looking result: it is the
        // «Пропущено» group, with a way back to fix it.
        Assert.Contains("1 draft created", cut.Markup);
        Assert.Single(cut.FindAll(".imp-row--skipped"));
        Assert.Single(cut.FindAll(".imp-fix"));
    }

    // ── layer 3: the row sheet (boards ImportAsk / ImportAskName) ──

    [Fact]
    public void Sheet_ARowThatDidNotParse_OpensWithItsOneWrongCell_AndFixingItReplacesTheRow()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Failure(new ScheduleImportRow(1, "Hatha;2026-09-02;25:00;09:30;12;hatha"), "schedule.import.start_time_unparseable")]);

        var cut = RenderPage();
        Parse(cut);
        cut.Find(".imp-fix").Click();

        Assert.Contains("Row 1 of 1", cut.Find(".imp-sheet-title").TextContent);
        Assert.Equal("25:00", cut.Find("input[name=import-sheet-value]").GetAttribute("value"));

        _schedule.NextParse = new ScheduleImportResult([ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(instructor: InstructorId))]);
        cut.Find("input[name=import-sheet-value]").Input("08:00");
        PressSheetKey(cut, 1);

        Assert.Equal("Hatha;2026-09-02;08:00;09:30;12;hatha", _schedule.LastParsedInput);
        Assert.Empty(cut.FindAll(".imp-sheet"));
        Assert.Single(cut.FindAll(".imp-row--ready"));
        Assert.Empty(cut.FindAll(".imp-row--skipped"));
    }

    [Fact]
    public void Sheet_AFixThatStillDoesNotParse_StaysOpenAndSaysWhy()
    {
        _schedule.ParseResult = new ScheduleImportResult(
            [ScheduleImportRowResult.Failure(new ScheduleImportRow(1, "Hatha;2026-09-02;25:00;09:30;12;hatha"), "schedule.import.start_time_unparseable")]);

        var cut = RenderPage();
        Parse(cut);
        cut.Find(".imp-fix").Click();
        _schedule.NextParse = new ScheduleImportResult([ScheduleImportRowResult.Failure(new ScheduleImportRow(1, "x"), "schedule.import.start_time_unparseable")]);
        PressSheetKey(cut, 1);

        Assert.Single(cut.FindAll(".imp-sheet"));
        Assert.NotEmpty(cut.Find(".imp-sheet-err").TextContent);
    }

    [Fact]
    public void Sheet_Skip_SetsTheRowAside_AndItNoLongerCountsAsAProblem()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Failure(new ScheduleImportRow(1, "broken"), "schedule.import.row_too_few_columns"),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "ok"), Draft(instructor: InstructorId)),
        ]);

        var cut = RenderPage();
        Parse(cut);
        cut.Find(".imp-fix").Click();
        PressSheetKey(cut, 0);

        Assert.Empty(cut.FindAll(".imp-sheet"));
        Assert.Empty(cut.FindAll(".imp-row--skipped"));
        Assert.Single(cut.FindAll(".imp-row--ready"));
    }

    // #7433 (DEC-251) — a skipped row is never lost: set aside in the sheet it leaves the review, but the END screen lists it under «Пропущено» with its «Виправити», beside the drafts that were created.
    [Fact]
    public void Result_ARowTheHostSkippedInTheSheet_IsStillListedUnderSkipped_WithItsFixKey()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Failure(new ScheduleImportRow(1, "broken"), "schedule.import.row_too_few_columns"),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "ok"), Draft(instructor: InstructorId)),
        ]);

        var cut = RenderPage();
        Parse(cut);
        cut.Find(".imp-fix").Click();
        PressSheetKey(cut, 0);
        Confirm(cut);

        Assert.Single(cut.FindAll(".imp-row--ready"));
        var skipped = Assert.Single(cut.FindAll(".imp-row--skipped"));
        Assert.Contains("broken", skipped.TextContent, StringComparison.Ordinal);
        Assert.Single(skipped.QuerySelectorAll(".imp-fix"));
    }

    // The fix of a skipped row brings it back: the sheet opens on it, and once fixed it is a row the host can create, not one that stays set aside.
    [Fact]
    public void Result_FixOnASkippedRow_ReopensItsSheet_AndTheFixedRowIsReadyToCreate()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Failure(new ScheduleImportRow(1, "Hatha;2026-09-02;25:00;09:30;12;hatha"), "schedule.import.start_time_unparseable"),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "ok"), Draft(instructor: InstructorId)),
        ]);

        var cut = RenderPage();
        Parse(cut);
        cut.Find(".imp-fix").Click();
        PressSheetKey(cut, 0);
        Confirm(cut);

        cut.Find(".imp-row--skipped .imp-fix").Click();
        Assert.Contains("Row 1 of 2", cut.Find(".imp-sheet-title").TextContent);

        _schedule.NextParse = new ScheduleImportResult([ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(instructor: InstructorId))]);
        cut.Find("input[name=import-sheet-value]").Input("08:00");
        PressSheetKey(cut, 1);

        Assert.Empty(cut.FindAll(".imp-sheet"));
        Assert.Equal(1, cut.FindAll(".imp-row--ready").Count(r => r.TextContent.Length > 0 && !r.ClassList.Contains("imp-row--skipped")));
    }

    [Fact]
    public void Sheet_AnUnknownTeacher_IsAddedToTheSpace_AndEveryRowThatNamedThemTakesIt()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Success(new ScheduleImportRow(1, "a"), Draft(unmatchedInstructor: "Iryna S.")),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "b"), Draft(unmatchedInstructor: "Iryna S.")),
        ]);

        var cut = RenderPage();
        Parse(cut);
        cut.Find(".imp-fix").Click();

        Assert.Equal("Iryna S.", cut.Find("input[name=import-sheet-value]").GetAttribute("value"));
        Assert.Contains("Not among the space", cut.Find(".imp-sheet-err").TextContent);

        PressSheetKey(cut, 1);

        Assert.Equal("Iryna S.", Assert.Single(_instructors.Created));
        Assert.Empty(cut.FindAll(".imp-sheet"));
        Assert.Equal(2, cut.FindAll(".imp-row--ready").Count);
    }

    [Fact]
    public void Sheet_AfterAFix_TheNextRowsSheetKeepsItsOwnDockKeys_NotThePanelsRelabelledOnes()
    {
        _schedule.ParseResult = new ScheduleImportResult(
        [
            ScheduleImportRowResult.Failure(new ScheduleImportRow(1, "Hatha;2026-09-02;25:00;09:30;12;hatha"), "schedule.import.start_time_unparseable"),
            ScheduleImportRowResult.Success(new ScheduleImportRow(2, "b"), Draft(unmatchedInstructor: "Iryna S.")),
        ]);

        var cut = RenderPage();
        Parse(cut);
        cut.Find(".imp-fix").Click();
        _schedule.NextParse = new ScheduleImportResult([ScheduleImportRowResult.Success(new ScheduleImportRow(1, "x"), Draft(instructor: InstructorId))]);
        PressSheetKey(cut, 1);

        // Fixing row 1 made one more row ready, so the panel's «Створити N» changed and the panel re-entered the dock.
        Assert.Contains("Row 2 of 2", cut.Find(".imp-sheet-title").TextContent);
        var keys = cut.Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Equal(["Skip", "Add"], keys.Select(k => k.Label).ToArray());
    }

    private static void PressSheetKey(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int index)
        => cut.InvokeAsync(async () =>
        {
            var dock = cut.Services.GetRequiredService<ShellDockState>();
            await dock.Current!.Keys![index].OnClick.InvokeAsync();
        }).GetAwaiter().GetResult();

    [Fact]
    public void Forbidden_PublishesNoDockKey_RatherThanOneThatDoesNothing()
    {
        var cut = RenderPageWithoutTenant();

        // A live «Розпізнати» over an access-denied body called a method that returned silently.
        Assert.Null(cut.Services.GetRequiredService<ShellDockState>().Current);
    }

    private static ScheduleImportDraftSlot Draft(
        Guid? hall = null, string? unmatchedHall = null, Guid? instructor = null, string? unmatchedInstructor = null)
        => new(
            "Morning hatha",
            new DateOnly(2026, 9, 2),
            new TimeOnly(8, 0),
            new TimeOnly(9, 30),
            12,
            "hatha",
            hall is { } h ? new HallId(h) : null,
            unmatchedHall,
            instructor is { } i ? new StudioInstructorId(i) : null,
            unmatchedInstructor,
            null,
            null);

    private static void Parse(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.Find("textarea[name=import-raw]").Change("anything — the fake parser ignores it");
        PressDockConfirm(cut);
    }

    private static void Confirm(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
        => PressDockConfirm(cut);

    // The confirm key lives on the shell dock, outside this page's own markup, so it is invoked through
    // the dock state the panel entered — the same route CreateSlotPageTests takes for save.
    private static void PressDockConfirm(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
        => cut.InvokeAsync(async () =>
        {
            var dock = cut.Services.GetRequiredService<ShellDockState>();
            await dock.Current!.OnSave.InvokeAsync();
        }).GetAwaiter().GetResult();

    // 1 instructor ("Margo") always resolves OptionPicker's Auto mode to Static — a fact with a
    // "Змінити"/Change promotion link, not a control — so picking one means promoting first.
    private static void ChooseDefaultInstructor(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var opField = DefaultOpField(cut, "Default instructor");
        opField.QuerySelector(".op-static-link")!.Click();
        PickChip(DefaultOpField(cut, "Default instructor"), "Margo");
    }

    private static IElement DefaultOpField(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label) =>
        cut.FindAll(".op-label").First(l => l.TextContent.Contains(label)).ParentElement!;

    // 2 halls always resolves Auto to Inline, so the field's chips are rendered up front — no promotion.
    private static IElement DefaultHallField(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        DefaultOpField(cut, "Default hall");

    // Row-level pickers carry no Label (OptionPicker's Name is reserved, never rendered to the DOM — see
    // its spec), so they are located positionally within their row's own .imp-picks: hall first,
    // instructor second, exactly the markup order ImportSchedulePage.razor renders them in.
    private static IElement RowOpField(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int rowIndex, bool hall)
    {
        // The review rows are compact (board ImportSched); a tap on a ready row, or «Виправити» on a skipped one, opens its two pickers.
        if (cut.FindAll(".imp-row")[rowIndex].QuerySelector(".imp-picks") is null)
            cut.FindAll(".imp-row")[rowIndex].QuerySelector(".imp-crow--btn, .imp-fix")!.Click();
        return cut.FindAll(".imp-row")[rowIndex].QuerySelectorAll(".imp-picks .op-field")[hall ? 0 : 1];
    }

    private static void PickChip(IElement opField, string optionText) =>
        opField.QuerySelectorAll(".opt-chip").First(c => c.TextContent.Contains(optionText)).Click();

    // The confirm key's LABEL is rendered by FlowDock, outside this page's render tree, so it is never in
    // cut.Markup. Read what the panel actually published to the dock — that is the thing under test.
    private static string DockSaveLabel(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
        => cut.Services.GetRequiredService<ShellDockState>().Current!.SaveLabel;

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        ViewAs(AppFacet.Host);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Admin"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", TenantGuid.ToString())
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<ImportSchedulePage>());
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPageWithoutTenant()
    {
        ViewAs(AppFacet.Host);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "Admin"), new Claim(ClaimTypes.Role, FlowOSRoles.Host)], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<ImportSchedulePage>());
    }

    private sealed class FakeInstructorClient : IStudioInstructorClient
    {
        public List<string> Created { get; } = [];

        public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken)
        {
            Created.Add(displayName);
            return Task.FromResult(new StudioInstructorDto(Guid.NewGuid(), displayName, null, avatarUrl));
        }

        public Task<IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.StudioLeaderDto>> GetLeadersAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioInstructorDto> CreateWithPhoneAsync(TenantId tenantId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task UpdateAsync(TenantId tenantId, Guid instructorId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task SetShowOnPublicPageAsync(TenantId tenantId, Guid instructorId, bool show, CancellationToken ct) => throw new NotSupportedException();
        public Task ArchiveAsync(TenantId tenantId, Guid instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> ReplaceFutureClassesAsync(TenantId tenantId, Guid fromInstructorId, Guid toInstructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioInstructorDto>>([new StudioInstructorDto(InstructorId, "Margo", null)]);

        public Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => Task.FromResult("/media/fake-avatar");

        public Task DeleteAsync(TenantId tenantId, Guid instructorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeScheduleImportClient : IScheduleAdminClient
    {
        public ScheduleImportResult ParseResult { get; set; } = new([]);
        public int? FailRowNumber { get; set; }
        public List<ScheduleImportConfirmRow> Confirmed { get; } = [];

        public ScheduleImportResult? NextParse { get; set; }
        public string? LastParsedInput { get; private set; }

        public ScheduleImportResult? NextIcsParse { get; set; }
        public List<(string Text, string ZoneId, DateOnly From, DateOnly Until, int Capacity, string? Discipline)> IcsParses { get; } = [];

        public Task<ScheduleImportResult> ParseIcsImportAsync(TenantId tenantId, string icsText, string studioTimeZoneId, DateOnly from, DateOnly until, int defaultCapacity, string? defaultDiscipline, CancellationToken cancellationToken)
        {
            IcsParses.Add((icsText, studioTimeZoneId, from, until, defaultCapacity, defaultDiscipline));
            return Task.FromResult(NextIcsParse ?? new ScheduleImportResult([]));
        }

        public Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
        {
            LastParsedInput = rawInput;
            var result = NextParse ?? ParseResult;
            NextParse = null;
            return Task.FromResult(result);
        }

        public Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(
            IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken cancellationToken)
        {
            Confirmed.AddRange(rows);
            return Task.FromResult<IReadOnlyList<ScheduleImportConfirmRowResult>>(
            [
                .. rows.Select(r => r.RowNumber == FailRowNumber
                    ? ScheduleImportConfirmRowResult.Failure(r.RowNumber, "schedule.hall_unavailable")
                    : ScheduleImportConfirmRowResult.Success(r.RowNumber, SlotDto(r)))
            ]);
        }

        private static ScheduleSlotDto SlotDto(ScheduleImportConfirmRow row) => new(
            Guid.NewGuid(), row.Command.Title, row.Command.StartUtc, row.Command.EndUtc,
            row.Command.Capacity, nameof(ScheduleSlotStatus.BookingOpen));

        public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HallDto>>(
            [
                new HallDto(DefaultHallId, "Sakura", 20, null, null, []),
                new HallDto(OtherHallId, "Bamboo hall", 12, null, null, []),
            ]);

        public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ScheduleSlotDto>([], 0, page, pageSize));

        public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([]);

        public Task<Guid> CreateSlotDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset? startUtc, DateTimeOffset? endUtc, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, FlowOS.Modules.Scheduling.Domain.ValueObjects.PlannedLeasedHall? rentedHall = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> CreateSlotSeriesDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<ScheduleSlotDto>> CreateVenuelessSeriesAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, FlowOS.Modules.Scheduling.Domain.ValueObjects.RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken ct, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool byInvitation = false, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
            => throw new NotSupportedException();

        public Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<SlotEditDto?>(null);

        public Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType? eventType = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null)
            => throw new NotSupportedException();

        public Task<SeriesEditResult> UpdateSlotSeriesAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken cancellationToken, bool? confidential = null, IReadOnlyList<string>? audiences = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, bool openForBooking = true, PlatformActorId? createdByActorId = null, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
            => throw new NotSupportedException();

        public Task<ScheduleSlotDto> OpenOwnSlotAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task DiscardOwnDraftAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteDraftAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> PlaceDraftInLeasedHallAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studioTenantId, Guid hallId, CancellationToken ct) => throw new NotSupportedException();
        public List<Guid> Opened { get; } = [];
        public bool FailOpenOnSecond { get; set; }

        public Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
        {
            if (FailOpenOnSecond && Opened.Count == 1 && !_failedOnce)
            {
                _failedOnce = true;
                throw new InvalidOperationException("schedule.hall_unavailable");
            }

            Opened.Add(slotId);
            return Task.FromResult(new ScheduleSlotDto(slotId, "x", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 1, nameof(ScheduleSlotStatus.BookingOpen)));
        }

        private bool _failedOnce;

        public Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken ct) => throw new NotSupportedException();


        public Task<ScheduleSlotDto> PauseSlotAsync(TenantId tenantId, Guid slotId, DateTimeOffset resumeAtUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> ResumeSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<ClassAvailabilityDto?>(null);

        public Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => Task.FromResult("/media/fake");

        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(false);
        public Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<SlotHostDetailDto?>(null);
    }
}
