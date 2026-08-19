// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Queries;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record ConsumeTelegramLinkCodeCommand(TenantId TenantId, string Code);

// Redeems the deep link's payload and answers WHICH PERSON it spoke for (#2570).
//
// Returns null when the code is unknown, expired, or already used. It does NOT throw for those: this
// runs inside a bot webhook, and a stranger typing "/start whatever" into the bot is an ordinary event,
// not an exception. What must never happen is a bad code producing a binding — so the caller gets null
// and binds nobody.
public sealed class ConsumeTelegramLinkCodeHandler
{
    private readonly ITelegramLinkCodeRepository _codes;
    private readonly TimeProvider _clock;

    public ConsumeTelegramLinkCodeHandler(ITelegramLinkCodeRepository codes, TimeProvider clock)
    {
        _codes = codes;
        _clock = clock;
    }

    public async Task<PlatformActorId?> HandleAsync(ConsumeTelegramLinkCodeCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Code))
            return null;

        var linkCode = await _codes
            .FindByCodeAsync(command.TenantId, command.Code, cancellationToken)
            .ConfigureAwait(false);

        // Unknown code, or one issued by a different tenant — the repository scopes by tenant, so a code
        // minted in one studio cannot bind a person in another.
        if (linkCode is null || !linkCode.IsRedeemable(_clock.GetUtcNow()))
            return null;

        // The aggregate is what enforces single-use. Telegram redelivers webhooks, so this exact call
        // WILL happen twice for one tap — and the second one must bind nobody new.
        var actorId = linkCode.Consume(_clock.GetUtcNow());

        // #2591 — a lost concurrency race means a truly simultaneous redemption won it first. Same
        // outcome as "already consumed": bind nobody here.
        var saved = await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (!saved)
            return null;

        return actorId;
    }
}
