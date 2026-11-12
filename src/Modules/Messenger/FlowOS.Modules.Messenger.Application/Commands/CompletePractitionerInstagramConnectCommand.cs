// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record CompletePractitionerInstagramConnectCommand(PlatformActorId ActorId, string Code, string RedirectUri);

// Meta v2 L1 (#10243) — the callback half of a teacher's «Підключити Instagram»: the code becomes a token only long enough to ask
// Instagram whose account consented; what is kept is that account's id and @username, confirmed.
public sealed class CompletePractitionerInstagramConnectHandler
{
    public const string AccountTaken = "messenger.instagram.account_taken";

    private readonly IInstagramLoginClient _instagram;
    private readonly IPractitionerInstagramConnectionRepository _connections;
    private readonly TimeProvider _clock;

    public CompletePractitionerInstagramConnectHandler(
        IInstagramLoginClient instagram, IPractitionerInstagramConnectionRepository connections, TimeProvider clock)
    {
        _instagram = instagram;
        _connections = connections;
        _clock = clock;
    }

    public async Task HandleAsync(CompletePractitionerInstagramConnectCommand command, CancellationToken cancellationToken)
    {
        var token = await _instagram.ExchangeCodeAsync(command.Code, command.RedirectUri, cancellationToken);
        var profile = await _instagram.GetProfileAsync(token, cancellationToken);
        var now = _clock.GetUtcNow();

        // A handle confirmed for one person is not confirmed for a second one at the same time: the second consent is refused, and the
        // first person keeps theirs until they disconnect.
        var holder = await _connections.FindConnectedByInstagramUserIdAsync(profile.UserId, cancellationToken);
        if (holder is not null && holder.ActorId != command.ActorId)
            throw new InvalidOperationException(AccountTaken);

        var existing = await _connections.FindByActorAsync(command.ActorId, cancellationToken);
        if (existing is not null)
            existing.Reconnect(profile.UserId, profile.Username, profile.AccountType, now);
        else
            await _connections.AddAsync(
                PractitionerInstagramConnection.Connect(command.ActorId, profile.UserId, profile.Username, profile.AccountType, now),
                cancellationToken);

        await _connections.SaveChangesAsync(cancellationToken);
    }
}
