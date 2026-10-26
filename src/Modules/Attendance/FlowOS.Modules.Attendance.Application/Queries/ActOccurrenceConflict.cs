// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Application.Queries;

// #8652 — what IActOccurrenceRepository.SaveChangesAsync throws (as an InvalidOperationException message, the domain's own
// error idiom) when another writer committed the same occurrence first. The aggregate has a row version, so the loser's
// save is refused instead of overwriting the winner; a command that can simply be run again reloads the aggregate and lets
// its guards answer against the winner's state (a second seal then fails with act.occurrence_already_sealed).
public static class ActOccurrenceConflict
{
    public const string Code = "act.occurrence_conflict";

    // One retry is enough to see the winner's committed state; a second conflict in a row is a genuinely busy row and is reported.
    private const int MaxAttempts = 2;

    // Runs a load-mutate-save attempt, once more from a fresh load when it lost the race. The attempt must keep every
    // side effect that is not rolled back by the refused save (notifications, visit consumption) outside the delegate.
    public static async Task<T> RunAsync<T>(Func<Task<T>> attempt)
    {
        for (var n = 1; ; n++)
        {
            try
            {
                return await attempt().ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == Code && n < MaxAttempts)
            {
                continue;
            }
        }
    }
}
