// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Notifications;

namespace FlowOS.App.PlatformServices;

// How many events are new, for the bell of the head (#13850).
internal sealed class ShellNewEvents(IMyEventsClient events, IShellIdentity identity) : ShellCount(identity)
{
    protected override async Task<int?> AskAsync(Guid actor, CancellationToken cancellationToken) =>
        await events.CountNewAsync(new PlatformActorId(actor), cancellationToken).ConfigureAwait(false);
}
