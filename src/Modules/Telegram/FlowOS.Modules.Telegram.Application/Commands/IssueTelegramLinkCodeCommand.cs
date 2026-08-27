// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record IssueTelegramLinkCodeCommand(TenantId TenantId, PlatformActorId ActorId);

// Mints the one-time code a Telegram deep link carries (#2570). See TelegramCredentialCode for the
// credential-strength rationale (shared with IssueTelegramGroupLinkCodeHandler, #4527).
public sealed class IssueTelegramLinkCodeHandler
{
    private readonly ITelegramLinkCodeRepository _codes;
    private readonly TimeProvider _clock;

    public IssueTelegramLinkCodeHandler(ITelegramLinkCodeRepository codes, TimeProvider clock)
    {
        _codes = codes;
        _clock = clock;
    }

    public async Task<string> HandleAsync(IssueTelegramLinkCodeCommand command, CancellationToken cancellationToken)
    {
        // Hand back the live one if they already have it. Every render of the settings page used to mint
        // a fresh credential, so a person who opened it ten times had ten valid links in the wild — each
        // single-use, but ten separate chances to leak. One at a time.
        var existing = await _codes
            .FindRedeemableForActorAsync(command.TenantId, command.ActorId, _clock.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            return existing.Code;

        var code = TelegramCredentialCode.Generate();

        var linkCode = TelegramLinkCode.Issue(command.TenantId, command.ActorId, code, _clock.GetUtcNow());

        await _codes.AddAsync(linkCode, cancellationToken).ConfigureAwait(false);
        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return code;
    }
}
