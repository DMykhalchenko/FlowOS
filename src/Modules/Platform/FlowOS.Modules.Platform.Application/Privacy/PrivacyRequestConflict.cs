// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Concurrency;

namespace FlowOS.Modules.Platform.Application.Privacy;

// #13591 — what IPrivacyRequestRepository.SaveChangesAsync throws when another writer committed the same request first (xmin, ADR-0029).
public static class PrivacyRequestConflict
{
    public const string Code = "privacy.request_conflict";

    public static Task RunAsync(Func<Task> attempt)
        => OptimisticConflict.RunAsync(Code, async () =>
        {
            await attempt().ConfigureAwait(false);
            return true;
        });
}
