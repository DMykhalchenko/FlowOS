// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Concurrency;

namespace FlowOS.Modules.Attendance.Application.Queries;

// #8652 — what IActOccurrenceRepository.SaveChangesAsync throws (as an InvalidOperationException message, the domain's own
// error idiom) when another writer committed the same occurrence first. The aggregate has a row version, so the loser's
// save is refused instead of overwriting the winner; a command that can simply be run again reloads the aggregate and lets
// its guards answer against the winner's state (a second seal then fails with act.occurrence_already_sealed).
public static class ActOccurrenceConflict
{
    public const string Code = "act.occurrence_conflict";

    // The retry itself is shared (ADR-0029); this keeps the occurrence's conflict code with the occurrence.
    public static Task<T> RunAsync<T>(Func<Task<T>> attempt)
        => OptimisticConflict.RunAsync(Code, attempt);
}
