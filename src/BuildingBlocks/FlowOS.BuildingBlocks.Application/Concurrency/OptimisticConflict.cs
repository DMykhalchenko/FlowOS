// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Concurrency;

// ADR-0029 — the one retry for an aggregate protected by an xmin row version (#8652, #6234). The repository's
// SaveChangesAsync turns the refused save into an InvalidOperationException carrying the aggregate's own conflict code;
// the command runs its whole load-mutate-save attempt again from a fresh load, so the domain guards answer against the
// winner's committed state.
public static class OptimisticConflict
{
    // One retry is enough to see the winner's committed state; a second conflict in a row is a genuinely busy row and is reported.
    public const int MaxAttempts = 2;

    // The attempt must keep every side effect that is not rolled back by the refused save (notifications, visit
    // consumption) outside the delegate.
    public static async Task<T> RunAsync<T>(string conflictCode, Func<Task<T>> attempt)
    {
        for (var n = 1; ; n++)
        {
            try
            {
                return await attempt().ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == conflictCode && n < MaxAttempts)
            {
                continue;
            }
        }
    }
}
