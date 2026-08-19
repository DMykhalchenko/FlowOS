// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Queries;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record ConsumeMessengerLinkCodeCommand(TenantId TenantId, string Code);

// Redeems the deep link's `ref` payload and answers WHICH PERSON it spoke for (#3858, mirrors
// ConsumeTelegramLinkCodeHandler exactly).
//
// Returns null when the code is unknown, expired, or already used. It does NOT throw for those: this
// runs inside an inbound webhook, and a stranger's PSID/IGSID arriving with a garbage ref is an ordinary
// event, not an exception. What must never happen is a bad code producing a binding — so the caller
// gets null and binds nobody.
public sealed class ConsumeMessengerLinkCodeHandler
{
    private readonly IMessengerLinkCodeRepository _codes;
    private readonly TimeProvider _clock;

    public ConsumeMessengerLinkCodeHandler(IMessengerLinkCodeRepository codes, TimeProvider clock)
    {
        _codes = codes;
        _clock = clock;
    }

    public async Task<PlatformActorId?> HandleAsync(ConsumeMessengerLinkCodeCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Code))
            return null;

        var linkCode = await _codes
            .FindByCodeAsync(command.TenantId, command.Code, cancellationToken)
            .ConfigureAwait(false);

        // Unknown code, or one issued by a different tenant — the repository scopes by tenant, so a
        // code minted in one studio cannot bind a person in another.
        if (linkCode is null || !linkCode.IsRedeemable(_clock.GetUtcNow()))
            return null;

        // The aggregate is what enforces single-use. Meta redelivers webhooks, so this exact call WILL
        // happen twice for one redemption — and the second one must bind nobody new.
        var actorId = linkCode.Consume(_clock.GetUtcNow());

        // A lost concurrency race means a truly simultaneous redemption won it first. Same outcome as
        // "already consumed": bind nobody here.
        var saved = await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (!saved)
            return null;

        return actorId;
    }
}
