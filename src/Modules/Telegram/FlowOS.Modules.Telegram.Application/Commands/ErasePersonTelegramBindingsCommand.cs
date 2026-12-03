// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application.Ports;

namespace FlowOS.Modules.Telegram.Application.Commands;

// #12080 (owner, 04.12) — a person's account was deleted: their Telegram bindings are deleted at once, not revoked. A revoked row would still
// hold the Telegram user and chat ids and the display name, and an active platform binding is what a Telegram sign-in resolves to an account —
// so with it gone the same Telegram user is a stranger to the platform and a sign-in can only register, never reach the deleted account.
public sealed record ErasePersonTelegramBindingsCommand(PlatformActorId ActorId);

public sealed record ErasePersonTelegramBindingsResult(int PlatformBindings, int SpaceBindings);

public sealed class ErasePersonTelegramBindingsHandler
{
    private readonly ITelegramPersonErasureStore _store;

    public ErasePersonTelegramBindingsHandler(ITelegramPersonErasureStore store) => _store = store;

    public async Task<ErasePersonTelegramBindingsResult> HandleAsync(ErasePersonTelegramBindingsCommand command, CancellationToken cancellationToken)
    {
        var (platform, space) = await _store.DeleteBindingsOfAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        return new ErasePersonTelegramBindingsResult(platform, space);
    }
}
