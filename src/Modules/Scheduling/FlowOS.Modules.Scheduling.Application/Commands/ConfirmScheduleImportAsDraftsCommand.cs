// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-251 (D21-I1, #7430) — one ready row, carried as an ordinary CreateScheduleSlotDraftCommand: the import creates DRAFTS (the wizard's «Чернетка», #7306), never slots, so
// nothing reaches the schedule, the calendars or the announcements until the host opens each draft for booking — and the checks that live there (the Pro gate, the overlap
// of a hall or an instructor, the discipline taxonomy) run then, with the keys of the create path. StartUtc/EndUtc are already true instants: the Web layer converts the
// row's wall-clock date and times through StudioTime, as it does for the manual form.
public sealed record ScheduleImportDraftRow(int RowNumber, CreateScheduleSlotDraftCommand Command);

public sealed record ConfirmScheduleImportAsDraftsCommand(TenantId TenantId, IReadOnlyList<ScheduleImportDraftRow> Rows);

public sealed record ScheduleImportDraftRowResult
{
    public required int RowNumber { get; init; }
    public ScheduleSlotId? DraftId { get; private init; }
    public string? Error { get; private init; }

    public static ScheduleImportDraftRowResult Success(int rowNumber, ScheduleSlotId draftId) => new() { RowNumber = rowNumber, DraftId = draftId };

    public static ScheduleImportDraftRowResult Failure(int rowNumber, string error) => new() { RowNumber = rowNumber, Error = error };
}

public sealed class ConfirmScheduleImportAsDraftsHandler
{
    private readonly CreateScheduleSlotDraftHandler _createDraft;

    public ConfirmScheduleImportAsDraftsHandler(CreateScheduleSlotDraftHandler createDraft) => _createDraft = createDraft;

    // Each row is created independently, as in ConfirmScheduleImportHandler: one row refused (a hall deleted since the parse) must not block the siblings the host already
    // accepted, and a storage failure on row 7 of 30 must not leave the first six written with no record of which they were.
    public async Task<IReadOnlyList<ScheduleImportDraftRowResult>> HandleAsync(ConfirmScheduleImportAsDraftsCommand command, CancellationToken cancellationToken)
    {
        // The import is the space's own: a row that names another tenant (or none) is a caller that mixed two batches, and nothing of this one is created.
        if (command.Rows.Any(r => r.Command.TenantId != command.TenantId))
            throw new InvalidOperationException("schedule.import_batch.row_tenant_mismatch");

        var results = new List<ScheduleImportDraftRowResult>(command.Rows.Count);

        foreach (var row in command.Rows)
        {
            try
            {
                var id = await _createDraft.HandleAsync(row.Command, cancellationToken).ConfigureAwait(false);
                results.Add(ScheduleImportDraftRowResult.Success(row.RowNumber, id));
            }
            catch (InvalidOperationException ex)
            {
                results.Add(ScheduleImportDraftRowResult.Failure(row.RowNumber, ex.Message));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                results.Add(ScheduleImportDraftRowResult.Failure(row.RowNumber, DomainErrorCodes.Schedule.ImportRowNotCreated));
            }
        }

        return results;
    }
}
