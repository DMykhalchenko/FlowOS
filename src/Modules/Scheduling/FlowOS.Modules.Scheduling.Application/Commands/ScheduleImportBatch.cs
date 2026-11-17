// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

/// <summary>DEC-251 (D21-I2, I3): where a row of an import stands. A row is <c>Ok</c> (ready to become a draft), <c>Error</c> (the import stops at it) or
/// <c>Skipped</c> (the host chose to go on without it; it is kept, with its reason, and can be corrected later). Explicit numbers: the status is held by the
/// session's batch, and an enum number that changes meaning would relabel a batch in flight.</summary>
public enum ScheduleImportRowStatus
{
    Ok = 0,
    Error = 1,
    Skipped = 2,
}

/// <summary>The field of a row an issue is about — what the sheet underlines in red.</summary>
public enum ScheduleImportField
{
    Row = 0,
    Title = 1,
    Date = 2,
    Time = 3,
    Capacity = 4,
    Discipline = 5,
    Price = 6,
    Leader = 7,
}

/// <summary>Why a row is not Ok: the reason key (localized like a domain error), the field it is about, and — for an unknown leader — the name as it was written, so the
/// sheet can offer «Додати інструктора · Обрати зі списку · Пропустити» (DEC-254) without asking the host to type it again.</summary>
public sealed record ScheduleImportRowIssue(string Reason, ScheduleImportField Field, string? UnknownLeaderName = null)
{
    public static ScheduleImportRowIssue FromReason(string reason) => new(reason, reason switch
    {
        DomainErrorCodes.Schedule.ImportTitleRequired => ScheduleImportField.Title,
        DomainErrorCodes.Schedule.ImportDateUnparseable => ScheduleImportField.Date,
        DomainErrorCodes.Schedule.ImportStartTimeUnparseable
            or DomainErrorCodes.Schedule.ImportEndTimeUnparseable
            or DomainErrorCodes.Schedule.ImportTimeRangeInvalid => ScheduleImportField.Time,
        DomainErrorCodes.Schedule.ImportCapacityInvalid => ScheduleImportField.Capacity,
        DomainErrorCodes.Schedule.ImportDisciplineRequired or DomainErrorCodes.Schedule.ImportDisciplineUnknown => ScheduleImportField.Discipline,
        DomainErrorCodes.Schedule.ImportPriceUnparseable => ScheduleImportField.Price,
        DomainErrorCodes.Schedule.ImportLeaderUnknown => ScheduleImportField.Leader,
        _ => ScheduleImportField.Row,
    });

    public static ScheduleImportRowIssue UnknownLeader(string name) => new(DomainErrorCodes.Schedule.ImportLeaderUnknown, ScheduleImportField.Leader, name);
}

/// <summary>One row of a batch: what the host pasted, what it parsed into (while it parses), and where it stands.</summary>
public sealed class ScheduleImportBatchRow
{
    public ScheduleImportRow Source { get; private set; }
    public ScheduleImportDraftSlot? Draft { get; private set; }
    public ScheduleImportRowStatus Status { get; private set; }

    /// <summary>Null exactly when the row is Ok. For a Skipped row it is the reason it was skipped for — kept, so the group «Пропущено» can say why.</summary>
    public ScheduleImportRowIssue? Issue { get; private set; }

    public int RowNumber => Source.RowNumber;

    internal ScheduleImportBatchRow(ScheduleImportRow source, ScheduleImportDraftSlot? draft, ScheduleImportRowStatus status, ScheduleImportRowIssue? issue)
    {
        Source = source;
        Draft = draft;
        Status = status;
        Issue = issue;
    }

    internal static ScheduleImportBatchRow From(ScheduleImportRowResult result)
    {
        if (result.IsSkippedHeader)
            return new ScheduleImportBatchRow(result.Row, null, ScheduleImportRowStatus.Skipped, ScheduleImportRowIssue.FromReason(DomainErrorCodes.Schedule.ImportRowIsHeader));

        if (result.Draft is not { } draft)
            return new ScheduleImportBatchRow(result.Row, null, ScheduleImportRowStatus.Error, ScheduleImportRowIssue.FromReason(result.ParseError ?? DomainErrorCodes.Schedule.ImportRowNotCreated));

        // A leader who matched no teacher or instructor of the space stops the import (DEC-254): a draft with an invented leader is a draft nobody can open.
        return string.IsNullOrWhiteSpace(draft.UnmatchedInstructorName)
            ? new ScheduleImportBatchRow(result.Row, draft, ScheduleImportRowStatus.Ok, null)
            : new ScheduleImportBatchRow(result.Row, draft, ScheduleImportRowStatus.Error, ScheduleImportRowIssue.UnknownLeader(draft.UnmatchedInstructorName));
    }

    internal void Apply(ScheduleImportBatchRow corrected, bool keepSkipped)
    {
        Source = corrected.Source;
        Draft = corrected.Draft;
        Issue = corrected.Issue;
        // A skipped row that is corrected into a good one re-enters the batch; one that is still wrong stays skipped, with its new reason.
        Status = corrected.Status == ScheduleImportRowStatus.Ok || !keepSkipped ? corrected.Status : ScheduleImportRowStatus.Skipped;
    }

    internal void Skip() => Status = ScheduleImportRowStatus.Skipped;

    internal void Resolve(StudioInstructorId instructor)
    {
        Draft = Draft! with { InstructorId = instructor, UnmatchedInstructorName = null };
        Issue = null;
        Status = ScheduleImportRowStatus.Ok;
    }

    internal void Fail(string reason)
    {
        Issue = ScheduleImportRowIssue.FromReason(reason);
        Status = ScheduleImportRowStatus.Error;
    }
}

/// <summary>
/// DEC-251 (D21-I2, I3, K13; #7430): the state of one import as the host works through it. Parsing gives every row a status; the import stops at the first
/// row that is in <c>Error</c> (<see cref="NextToResolve"/>), the host fixes it (<see cref="Correct"/>, <see cref="ResolveLeader"/>) or skips it (<see cref="Skip"/>) and goes
/// on; a skipped row is never dropped and can be corrected after the rest is done, re-entering the batch as Ok. What is Ok becomes drafts, never slots
/// (<see cref="ConfirmScheduleImportAsDraftsHandler"/>). The batch holds no clock, no repository and no tenant: the session keeps it, the handlers parse and create.
/// </summary>
public sealed class ScheduleImportBatch
{
    private readonly List<ScheduleImportBatchRow> _rows;

    private ScheduleImportBatch(List<ScheduleImportBatchRow> rows) => _rows = rows;

    public static ScheduleImportBatch From(ScheduleImportResult parsed)
        => new([.. parsed.Rows.Select(ScheduleImportBatchRow.From)]);

    public IReadOnlyList<ScheduleImportBatchRow> Rows => _rows;

    public int Total => _rows.Count;

    /// <summary>«Готово · 6 з 12»: the rows that are ready.</summary>
    public int DoneCount => _rows.Count(r => r.Status == ScheduleImportRowStatus.Ok);

    public IReadOnlyList<ScheduleImportBatchRow> Done => [.. _rows.Where(r => r.Status == ScheduleImportRowStatus.Ok)];

    /// <summary>The group «Пропущено»: kept with its reason.</summary>
    public IReadOnlyList<ScheduleImportBatchRow> Skipped => [.. _rows.Where(r => r.Status == ScheduleImportRowStatus.Skipped)];

    /// <summary>The row the import stops at — the first one still in error — or null when nothing waits for the host.</summary>
    public ScheduleImportBatchRow? NextToResolve => _rows.FirstOrDefault(r => r.Status == ScheduleImportRowStatus.Error);

    /// <summary>True when no row is in error: every row is either ready or skipped on purpose, so «Створити N чернеток» may be pressed.</summary>
    public bool IsReadyToConfirm => NextToResolve is null;

    /// <summary>Skips a row the import stopped at. It stays in the batch, with the reason it was in error for.</summary>
    public void Skip(int rowNumber)
    {
        var row = Find(rowNumber);
        if (row.Status != ScheduleImportRowStatus.Error)
            throw new InvalidOperationException("schedule.import_batch.row_not_in_error");

        row.Skip();
    }

    /// <summary>Replaces a row with its corrected text parsed again (<see cref="ParseScheduleImportHandler.ParseRowAsync"/>). An error row becomes Ok or stays in error with the new
    /// reason; a skipped row becomes Ok — it re-enters the batch — or stays skipped with the new reason. A row that is already Ok is corrected too: the host may change their mind.</summary>
    public void Correct(int rowNumber, ScheduleImportRowResult reparsed)
    {
        var row = Find(rowNumber);
        if (reparsed.Row.RowNumber != rowNumber)
            throw new InvalidOperationException("schedule.import_batch.row_mismatch");

        row.Apply(ScheduleImportBatchRow.From(reparsed), keepSkipped: row.Status == ScheduleImportRowStatus.Skipped);
    }

    /// <summary>The unknown leader is resolved to an instructor of the space — picked from the list, or the one just added (DEC-254).</summary>
    public void ResolveLeader(int rowNumber, StudioInstructorId instructor)
    {
        var row = Find(rowNumber);
        if (row.Issue is not { Field: ScheduleImportField.Leader } || row.Draft is null)
            throw new InvalidOperationException("schedule.import_batch.row_has_no_unknown_leader");

        row.Resolve(instructor);
    }

    /// <summary>Applies what creating the drafts answered: a row that could not be created goes back to Error with that reason, so the host fixes or skips it like any other.</summary>
    public void Apply(IReadOnlyList<ScheduleImportDraftRowResult> results)
    {
        foreach (var result in results.Where(r => r.Error is not null))
            Find(result.RowNumber).Fail(result.Error!);
    }

    private ScheduleImportBatchRow Find(int rowNumber)
        => _rows.FirstOrDefault(r => r.RowNumber == rowNumber)
           ?? throw new InvalidOperationException("schedule.import_batch.row_not_found");
}
