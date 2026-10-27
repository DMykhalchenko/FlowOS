// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Concurrency;

namespace FlowOS.Modules.Gamification.Application.Queries;

// ADR-0029 / #8796 — what a Gamification repository's SaveChangesAsync throws (as an InvalidOperationException message, the domain's own
// error idiom) when another writer inserted the same achievement, point transaction or reward grant first. Each is held by a unique
// index over (tenant, subject, source|type) with NULLS NOT DISTINCT; the handlers check «already there?» and then insert, so two
// deliveries of one event both pass the check and the second insert is refused by the index. The handler runs again from a fresh
// read, finds the winner's row and returns as the idempotent no-op it always meant to be, instead of failing the outbox delivery.
public static class GamificationConflict
{
    public const string Code = "gamification.conflict";

    public static Task<T> RunAsync<T>(Func<Task<T>> attempt)
        => OptimisticConflict.RunAsync(Code, attempt);

    public static Task RunAsync(Func<Task> attempt)
        => OptimisticConflict.RunAsync(Code, async () =>
        {
            await attempt().ConfigureAwait(false);
            return true;
        });
}
