// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Concurrency;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// ADR-0029 / #12370 — what ISubscriptionRepository.SaveChangesAsync throws when another writer committed the same subscription first.
// The command runs again from a fresh load, so the aggregate's guards answer against the winner's state.
public static class SubscriptionConflict
{
    public const string Code = "platform.subscription.concurrent_update";

    public static Task RunAsync(Func<Task> attempt)
        => OptimisticConflict.RunAsync(Code, async () =>
        {
            await attempt().ConfigureAwait(false);
            return true;
        });
}
