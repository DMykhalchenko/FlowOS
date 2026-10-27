// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Concurrency;

namespace FlowOS.Modules.Memberships.Application.Queries;

// ADR-0029 / #8798 — what IMembershipRepository.SaveChangesAsync throws (as an InvalidOperationException message, the domain's own
// error idiom) when another writer committed the same membership first. The command runs again from a fresh load, so the
// aggregate's guards answer against the winner's state: a second consumption of a one-visit membership then fails with
// membership.visits_exhausted instead of spending the visit twice.
public static class MembershipConflict
{
    public const string Code = "membership.conflict";

    public static Task<T> RunAsync<T>(Func<Task<T>> attempt)
        => OptimisticConflict.RunAsync(Code, attempt);
}
