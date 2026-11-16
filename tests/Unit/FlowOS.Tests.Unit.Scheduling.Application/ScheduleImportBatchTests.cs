using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// DEC-251 (D21-I2, I3, N4; #7430) — a row has a status, the import stops at a row in error, a skipped row is kept and can be corrected later, and what is Ok becomes
// drafts. Fed real parse results: the statuses are only worth what the parser gives them.
public sealed class ScheduleImportBatchTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private const string Date = "2027-03-15";

    private readonly FakeHallRepository _halls = new();
    private readonly FakeStudioInstructorRepository _instructors = new();

    private ParseScheduleImportHandler Parser() => new(_halls, _instructors, new FakeDisciplineTaxonomyReader());

    private static string Good(string title = "Morning Flow", string leader = "") =>
        $"{title}\t{Date}\t19:00\t20:00\t10\tHatha\t\t{leader}";

    private async Task<ScheduleImportBatch> BatchOf(params string[] lines)
        => ScheduleImportBatch.From(await Parser().HandleAsync(new ParseScheduleImportCommand(Tenant, string.Join('\n', lines)), CancellationToken.None));

    private Task<ScheduleImportRowResult> Reparse(int rowNumber, string line)
        => Parser().ParseRowAsync(Tenant, new ScheduleImportRow(rowNumber, line), CancellationToken.None);

    // ─── statuses ────────────────────────────────────────────────────────────

    [Fact]
    public async Task AGoodRow_IsOk_AndCarriesNoIssue()
    {
        var batch = await BatchOf(Good());

        var row = Assert.Single(batch.Rows);
        Assert.Equal(ScheduleImportRowStatus.Ok, row.Status);
        Assert.Null(row.Issue);
        Assert.NotNull(row.Draft);
        Assert.Equal(1, batch.DoneCount);
        Assert.True(batch.IsReadyToConfirm);
    }

    [Fact]
    public async Task ABadRow_IsAnError_WithItsReasonAndTheFieldToUnderline()
    {
        var batch = await BatchOf(Good(), $"Yin\t{Date}\t19:00\t20:00\tmany\tHatha");

        var row = batch.Rows[1];
        Assert.Equal(ScheduleImportRowStatus.Error, row.Status);
        Assert.Equal(DomainErrorCodes.Schedule.ImportCapacityInvalid, row.Issue!.Reason);
        Assert.Equal(ScheduleImportField.Capacity, row.Issue.Field);
        Assert.Null(row.Draft);
        Assert.Equal(1, batch.DoneCount);
        Assert.False(batch.IsReadyToConfirm);
    }

    [Theory]
    [InlineData("Yin\t2026-13-45\t19:00\t20:00\t10\tHatha", ScheduleImportField.Date)]
    [InlineData("\t{date}\t19:00\t20:00\t10\tHatha", ScheduleImportField.Title)]
    [InlineData("Yin\t{date}\t20:00\t19:00\t10\tHatha", ScheduleImportField.Time)]
    [InlineData("Yin\t{date}\t19:00\t20:00\t10\t", ScheduleImportField.Discipline)]
    [InlineData("Yin\t{date}\t19:00\t20:00\t10\tHatha\t\t\tfree", ScheduleImportField.Price)]
    [InlineData("Yin\t{date}", ScheduleImportField.Row)]
    public async Task EachErrorNamesTheFieldItIsAbout(string line, ScheduleImportField field)
    {
        var batch = await BatchOf(Good(), line.Replace("{date}", Date));

        Assert.Equal(field, batch.Rows[1].Issue!.Field);
    }

    [Fact]
    public async Task TheHeaderRow_IsSkipped_WithItsReason_NotDropped()
    {
        var batch = await BatchOf("Title,Date,Start,End,Capacity,Discipline", Good().Replace('\t', ','));

        Assert.Equal(2, batch.Total);
        Assert.Equal(ScheduleImportRowStatus.Skipped, batch.Rows[0].Status);
        Assert.Equal(DomainErrorCodes.Schedule.ImportRowIsHeader, batch.Rows[0].Issue!.Reason);
        Assert.Single(batch.Skipped);
        Assert.True(batch.IsReadyToConfirm);
    }

    // ─── an unknown leader stops the import and is carried (DEC-254) ─────────

    [Fact]
    public async Task AnUnknownLeader_StopsTheImport_AndCarriesTheNameAsWritten()
    {
        var batch = await BatchOf(Good(leader: "Олена Коваль"));

        var row = batch.NextToResolve!;
        Assert.Equal(ScheduleImportRowStatus.Error, row.Status);
        Assert.Equal(DomainErrorCodes.Schedule.ImportLeaderUnknown, row.Issue!.Reason);
        Assert.Equal(ScheduleImportField.Leader, row.Issue.Field);
        Assert.Equal("Олена Коваль", row.Issue.UnknownLeaderName);
        Assert.NotNull(row.Draft);
        Assert.Equal(0, batch.DoneCount);
    }

    [Fact]
    public async Task AKnownLeader_IsNotAnIssue()
    {
        await _instructors.AddAsync(StudioInstructor.Create(Tenant, "Олена Коваль"), CancellationToken.None);

        var batch = await BatchOf(Good(leader: "Олена Коваль"));

        Assert.Equal(ScheduleImportRowStatus.Ok, batch.Rows[0].Status);
        Assert.NotNull(batch.Rows[0].Draft!.InstructorId);
    }

    [Fact]
    public async Task ResolvingTheLeader_MakesTheRowOk_WithThePickedInstructor()
    {
        var batch = await BatchOf(Good(leader: "Олена Коваль"));
        var instructor = StudioInstructor.Create(Tenant, "Олена Коваль");

        batch.ResolveLeader(1, instructor.Id);

        var row = batch.Rows[0];
        Assert.Equal(ScheduleImportRowStatus.Ok, row.Status);
        Assert.Null(row.Issue);
        Assert.Equal(instructor.Id, row.Draft!.InstructorId);
        Assert.Null(row.Draft.UnmatchedInstructorName);
    }

    [Fact]
    public async Task ResolvingALeader_OfARowThatHasNoUnknownLeader_IsRefused()
    {
        var batch = await BatchOf(Good(), $"Yin\t{Date}\t19:00\t20:00\tmany\tHatha");

        Assert.Equal("schedule.import_batch.row_has_no_unknown_leader", Assert.Throws<InvalidOperationException>(() => batch.ResolveLeader(1, StudioInstructor.Create(Tenant, "X").Id)).Message);
        Assert.Equal("schedule.import_batch.row_has_no_unknown_leader", Assert.Throws<InvalidOperationException>(() => batch.ResolveLeader(2, StudioInstructor.Create(Tenant, "X").Id)).Message);
    }

    // ─── stop, correct, resume ───────────────────────────────────────────────

    [Fact]
    public async Task TheImportStopsAtTheFirstRowInError_AndResumesAtTheNextOneAfterACorrection()
    {
        var batch = await BatchOf(Good("A"), $"B\t{Date}\t19:00\t20:00\tmany\tHatha", Good("C"), $"D\t{Date}\t19:00\t20:00\t0\tHatha");

        Assert.Equal(2, batch.NextToResolve!.RowNumber);

        batch.Correct(2, await Reparse(2, $"B\t{Date}\t19:00\t20:00\t12\tHatha"));

        Assert.Equal(ScheduleImportRowStatus.Ok, batch.Rows[1].Status);
        Assert.Equal(12, batch.Rows[1].Draft!.Capacity);
        Assert.Equal(4, batch.NextToResolve!.RowNumber);
        Assert.Equal(3, batch.DoneCount);
    }

    [Fact]
    public async Task ACorrectionThatIsStillWrong_KeepsTheRowInError_WithTheNewReason()
    {
        var batch = await BatchOf($"B\t{Date}\t19:00\t20:00\tmany\tHatha");

        batch.Correct(1, await Reparse(1, $"B\t{Date}\tlate\t20:00\t10\tHatha"));

        Assert.Equal(ScheduleImportRowStatus.Error, batch.Rows[0].Status);
        Assert.Equal(DomainErrorCodes.Schedule.ImportStartTimeUnparseable, batch.Rows[0].Issue!.Reason);
        Assert.Equal(ScheduleImportField.Time, batch.Rows[0].Issue!.Field);
    }

    [Fact]
    public async Task ASkippedRow_IsKeptWithItsReason_AndTheRestCanBeCreated()
    {
        var batch = await BatchOf(Good("A"), $"B\t{Date}\t19:00\t20:00\tmany\tHatha", Good("C"));

        batch.Skip(2);

        var skipped = Assert.Single(batch.Skipped);
        Assert.Equal(2, skipped.RowNumber);
        Assert.Equal(DomainErrorCodes.Schedule.ImportCapacityInvalid, skipped.Issue!.Reason);
        Assert.Equal($"B\t{Date}\t19:00\t20:00\tmany\tHatha", skipped.Source.RawText);
        Assert.Equal(2, batch.DoneCount);
        Assert.Null(batch.NextToResolve);
        Assert.True(batch.IsReadyToConfirm);
    }

    [Fact]
    public async Task ASkippedRow_CorrectedLater_ReEntersTheBatchAsOk()
    {
        var batch = await BatchOf(Good("A"), $"B\t{Date}\t19:00\t20:00\tmany\tHatha");
        batch.Skip(2);

        batch.Correct(2, await Reparse(2, $"B\t{Date}\t19:00\t20:00\t8\tHatha"));

        Assert.Equal(ScheduleImportRowStatus.Ok, batch.Rows[1].Status);
        Assert.Empty(batch.Skipped);
        Assert.Equal(2, batch.DoneCount);
    }

    [Fact]
    public async Task ASkippedRow_CorrectedBadlyAgain_StaysSkipped_WithTheNewReason()
    {
        var batch = await BatchOf(Good("A"), $"B\t{Date}\t19:00\t20:00\tmany\tHatha");
        batch.Skip(2);

        batch.Correct(2, await Reparse(2, $"B\t{Date}\t19:00\t20:00\t0\tHatha"));

        Assert.Equal(ScheduleImportRowStatus.Skipped, batch.Rows[1].Status);
        Assert.Single(batch.Skipped);
        Assert.Null(batch.NextToResolve);
    }

    [Fact]
    public async Task OnlyARowInError_CanBeSkipped()
    {
        var batch = await BatchOf(Good(), $"B\t{Date}\t19:00\t20:00\tmany\tHatha");

        Assert.Equal("schedule.import_batch.row_not_in_error", Assert.Throws<InvalidOperationException>(() => batch.Skip(1)).Message);
        batch.Skip(2);
        Assert.Equal("schedule.import_batch.row_not_in_error", Assert.Throws<InvalidOperationException>(() => batch.Skip(2)).Message);
    }

    [Fact]
    public async Task ARowThatIsNotThere_IsRefused_AndACorrectionOfAnotherRowIsRefused()
    {
        var batch = await BatchOf(Good());

        Assert.Equal("schedule.import_batch.row_not_found", Assert.Throws<InvalidOperationException>(() => batch.Skip(9)).Message);
        Assert.Equal("schedule.import_batch.row_mismatch", Assert.Throws<InvalidOperationException>(() => batch.Correct(1, new ScheduleImportRowResult { Row = new ScheduleImportRow(2, "x") })).Message);
    }

    [Fact]
    public async Task ARowAlreadyOk_MayBeCorrected_TheHostChangedTheirMind()
    {
        var batch = await BatchOf(Good());

        batch.Correct(1, await Reparse(1, Good("Renamed")));

        Assert.Equal("Renamed", batch.Rows[0].Draft!.Title);
        Assert.Equal(ScheduleImportRowStatus.Ok, batch.Rows[0].Status);
    }

    // ─── what creating the drafts answers ────────────────────────────────────

    [Fact]
    public async Task ARowThatCouldNotBeCreated_GoesBackToError_WithTheReason_AndTheOthersAreUntouched()
    {
        var batch = await BatchOf(Good("A"), Good("B"));

        batch.Apply([
            ScheduleImportDraftRowResult.Success(1, new Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId(Guid.NewGuid())),
            ScheduleImportDraftRowResult.Failure(2, "schedule.hall_not_found")]);

        Assert.Equal(ScheduleImportRowStatus.Ok, batch.Rows[0].Status);
        Assert.Equal(ScheduleImportRowStatus.Error, batch.Rows[1].Status);
        Assert.Equal("schedule.hall_not_found", batch.Rows[1].Issue!.Reason);
        Assert.Equal(2, batch.NextToResolve!.RowNumber);
    }
}
