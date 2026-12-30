// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;

namespace FlowOS.Web.Feed;

// #13836 — the rule of FeedPage's «Наступне заняття»: behind its release flag, and gone once the person closed it or the hint under the same ended class.
internal sealed class NextClassClient(INextClassReader reader, IHiddenBannerClient hidden, IReleaseFlagGate releases) : INextClassClient
{
    public async Task<NextClass?> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (!releases.IsEnabled(ReleaseFlags.FeedNextClass) || await reader.GetAsync(actor, cancellationToken).ConfigureAwait(false) is not { } next)
            return null;

        var closed = await hidden.GetAsync(actor, cancellationToken).ConfigureAwait(false);
        return closed.Any(h => h.SlotId == next.AfterSlotId && h.Kind is HiddenBannerKind.NextClass or HiddenBannerKind.WaiterHint) ? null : next;
    }

    // Only the offer that stands now can be hidden, so a caller cannot fill the table with ids of its own.
    public async Task HideAsync(PlatformActorId actor, Guid afterSlotId, CancellationToken cancellationToken)
    {
        if (await GetAsync(actor, cancellationToken).ConfigureAwait(false) is { } next && next.AfterSlotId == afterSlotId)
            await hidden.HideAsync(actor, HiddenBannerKind.NextClass, afterSlotId, null, cancellationToken).ConfigureAwait(false);
    }
}
