// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record IssueTelegramGroupLinkCodeCommand(TenantId TenantId, PlatformActorId ActorId);

// Mints the code a host pastes as "/confirm <code>" inside the group they want to register (#4527).
// Mirrors IssueTelegramLinkCodeHandler's shape exactly, including the "hand back the live one" reuse:
// a live code minted on every render of Studio settings is a pile of live credentials, one per page
// view, each a separate chance to leak. See TelegramCredentialCode for the shared credential generation.
public sealed class IssueTelegramGroupLinkCodeHandler
{
    private readonly ITelegramGroupLinkCodeRepository _codes;
    private readonly TimeProvider _clock;

    public IssueTelegramGroupLinkCodeHandler(ITelegramGroupLinkCodeRepository codes, TimeProvider clock)
    {
        _codes = codes;
        _clock = clock;
    }

    public async Task<string> HandleAsync(IssueTelegramGroupLinkCodeCommand command, CancellationToken cancellationToken)
    {
        var existing = await _codes
            .FindRedeemableForActorAsync(command.TenantId, command.ActorId, _clock.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            return existing.Code;

        var code = TelegramCredentialCode.Generate();

        var linkCode = TelegramGroupLinkCode.Issue(command.TenantId, command.ActorId, code, _clock.GetUtcNow());

        await _codes.AddAsync(linkCode, cancellationToken).ConfigureAwait(false);
        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return code;
    }
}
