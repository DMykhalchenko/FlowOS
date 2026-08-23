// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #4335 — one accepted draft, carried as an ordinary CreateScheduleSlotCommand so confirming a batch
// reuses CreateScheduleSlotHandler exactly as a manual create would: every existing guard (discipline
// taxonomy, hall capacity, the #3352 overlap check, ...) fires identically, nothing about import
// bypasses them. StartUtc/EndUtc are already true instants here — the Web layer converts the draft's
// wall-clock Date/StartTime/EndTime via StudioTime before building this, the same conversion the
// manual create form performs, since this Application layer never resolves a time zone.
public sealed record ScheduleImportConfirmRow(int RowNumber, CreateScheduleSlotCommand Command);

public sealed record ConfirmScheduleImportCommand(IReadOnlyList<ScheduleImportConfirmRow> Rows);

// #4335 — RowNumber ties a result back to the row the host reviewed, so a confirm-time failure (a
// hall deleted between parse and confirm, or a #3352 overlap between two accepted drafts, e.g.) can
// be shown against the exact row rather than only as an anonymous batch failure.
public sealed record ScheduleImportConfirmRowResult
{
    public required int RowNumber { get; init; }
    public ScheduleSlotDto? Created { get; private init; }
    public string? Error { get; private init; }

    public static ScheduleImportConfirmRowResult Success(int rowNumber, ScheduleSlotDto dto) =>
        new() { RowNumber = rowNumber, Created = dto };

    public static ScheduleImportConfirmRowResult Failure(int rowNumber, string error) =>
        new() { RowNumber = rowNumber, Error = error };
}

public sealed class ConfirmScheduleImportHandler
{
    private readonly CreateScheduleSlotHandler _createSlot;

    public ConfirmScheduleImportHandler(CreateScheduleSlotHandler createSlot)
    {
        _createSlot = createSlot;
    }

    // #4335 (open question #5, v1 default) — each row is created independently: one row failing at
    // confirm time must not roll back or block the siblings the host already reviewed and accepted.
    public async Task<IReadOnlyList<ScheduleImportConfirmRowResult>> HandleAsync(
        ConfirmScheduleImportCommand command, CancellationToken cancellationToken)
    {
        var results = new List<ScheduleImportConfirmRowResult>(command.Rows.Count);

        foreach (var row in command.Rows)
        {
            try
            {
                var dto = await _createSlot.HandleAsync(row.Command, cancellationToken).ConfigureAwait(false);
                results.Add(ScheduleImportConfirmRowResult.Success(row.RowNumber, dto));
            }
            catch (InvalidOperationException ex)
            {
                results.Add(ScheduleImportConfirmRowResult.Failure(row.RowNumber, ex.Message));
            }
            // #4338 — per-row independence has to hold for EVERY failure, not only the domain's own. Each
            // row commits its own SaveChanges, so a DbUpdateException on row 7 of 30 used to propagate out
            // of this loop with the first six already written and NO record of which those were: the caller
            // could only report a generic failure, and re-running hit the overlap guard on the rows that
            // had silently succeeded. Cancellation is deliberately NOT swallowed — that is the caller
            // giving up, not a row failing.
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                results.Add(ScheduleImportConfirmRowResult.Failure(row.RowNumber, DomainErrorCodes.Schedule.ImportRowNotCreated));
            }
        }

        return results;
    }
}
