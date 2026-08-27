// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record AdoptTelegramBindingCommand(TenantId TenantId, string Code, PlatformActorId ActorId);

// The web side of #4514's reverse flow: a signed-in person enters the code the bot's bare-/start reply
// carried, naming the exact Pending binding that reached the bot but had no name. Possession of the code
// is the whole proof — this is deliberately NOT "exactly one Pending binding exists, therefore it is
// you": two people pressing Start on the same bot in the same window must never let one person's chat be
// handed to the other. The code names WHICH TelegramUserId; BindTelegramIdentityHandler does the actual
// Pending -> Active transition — no second write path onto TelegramIdentityBinding.
public sealed class AdoptTelegramBindingHandler
{
    private readonly ITelegramBindingAdoptionCodeRepository _codes;
    private readonly BindTelegramIdentityHandler _bind;
    private readonly TimeProvider _clock;

    public AdoptTelegramBindingHandler(
        ITelegramBindingAdoptionCodeRepository codes, BindTelegramIdentityHandler bind, TimeProvider clock)
    {
        _codes = codes;
        _bind = bind;
        _clock = clock;
    }

    public async Task<TelegramBindingDto> HandleAsync(
        AdoptTelegramBindingCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Code))
            throw new InvalidOperationException("telegram.binding_adoption_code.not_found");

        var now = _clock.GetUtcNow();

        // Unknown, or issued for a different tenant's bot — the repository scopes by tenant, so a code a
        // bot minted for one studio cannot adopt a binding in another.
        var adoptionCode = await _codes
            .FindByCodeAsync(command.TenantId, command.Code.Trim(), cancellationToken)
            .ConfigureAwait(false);

        if (adoptionCode is null)
            throw new InvalidOperationException("telegram.binding_adoption_code.not_found");

        // The aggregate enforces single-use and expiry; a bad state throws its own dot-namespaced code,
        // which DomainAction.TryAsync on the Web side already knows how to localize.
        var telegramUserId = adoptionCode.Consume(now);

        // #2591's contract, same shape as the deep-link code: a lost concurrency race means a truly
        // simultaneous redemption won it first, and must be treated exactly like "already used".
        var saved = await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (!saved)
            throw new InvalidOperationException("telegram.binding_adoption_code.already_used");

        return await _bind.HandleAsync(
            new BindTelegramIdentityCommand(command.TenantId, telegramUserId, null, command.ActorId, null, null),
            cancellationToken).ConfigureAwait(false);
    }
}
