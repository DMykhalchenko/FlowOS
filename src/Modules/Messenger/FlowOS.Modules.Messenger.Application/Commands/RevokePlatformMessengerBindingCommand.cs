// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record RevokePlatformMessengerBindingCommand(
    PlatformActorId ActorId, MessengerSurface Surface, string Reason);

// #7121 — «Відключити». Revokes every live row the person has on that surface (the active one, a failed one
// and any pending code), so a link they minted earlier cannot reconnect them behind their back.
// FlowOS-side only: Meta offers no call to unsubscribe a PSID. Idempotent, like the aggregate's own Revoke:
// a double click or a retry after a timeout finds nothing live and succeeds rather than showing an error for
// work that already happened.
public sealed class RevokePlatformMessengerBindingHandler
{
    private readonly IPlatformMessengerBindingRepository _bindings;
    private readonly TimeProvider _clock;

    public RevokePlatformMessengerBindingHandler(IPlatformMessengerBindingRepository bindings, TimeProvider clock)
    {
        _bindings = bindings;
        _clock = clock;
    }

    public async Task HandleAsync(RevokePlatformMessengerBindingCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var live = (await _bindings.FindLiveForActorAsync(command.ActorId, now, cancellationToken).ConfigureAwait(false))
            .Where(b => b.Surface == command.Surface)
            .ToList();

        if (live.Count == 0)
            return;

        foreach (var binding in live)
            binding.Revoke(command.Reason, now);

        await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
