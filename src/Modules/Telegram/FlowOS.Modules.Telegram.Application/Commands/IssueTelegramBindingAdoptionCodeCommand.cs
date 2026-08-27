// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record IssueTelegramBindingAdoptionCodeCommand(TenantId TenantId, long TelegramUserId);

// Mints the one-time code a bare /start carries in its reply (#4514) — the reverse of
// IssueTelegramLinkCodeCommand: THIS code is issued by the bot, for a Telegram account it can already
// reach but cannot yet name, so the signed-in person can name it from Notifications settings.
public sealed class IssueTelegramBindingAdoptionCodeHandler
{
    private readonly ITelegramBindingAdoptionCodeRepository _codes;
    private readonly TimeProvider _clock;

    public IssueTelegramBindingAdoptionCodeHandler(ITelegramBindingAdoptionCodeRepository codes, TimeProvider clock)
    {
        _codes = codes;
        _clock = clock;
    }

    public async Task<string> HandleAsync(
        IssueTelegramBindingAdoptionCodeCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        // Hand back the live one if this account already has it. A bare /start Telegram itself may
        // redeliver as a webhook retry, and each earlier reply already carried a code — minting a new one
        // every time would leave stale codes in the chat history that no longer match what Confirm expects.
        var existing = await _codes
            .FindRedeemableForTelegramUserAsync(command.TenantId, command.TelegramUserId, now, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            return existing.Code;

        var code = TelegramCredentialCode.GenerateShort();
        var adoptionCode = TelegramBindingAdoptionCode.Issue(command.TenantId, command.TelegramUserId, code, now);

        await _codes.AddAsync(adoptionCode, cancellationToken).ConfigureAwait(false);
        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return code;
    }
}
