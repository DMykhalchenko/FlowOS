// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record IssueMessengerLinkCodeCommand(TenantId TenantId, PlatformActorId ActorId, MessengerSurface Surface);

// Mints the one-time code an m.me/ig.me deep link's `ref` parameter carries (#3858, mirrors
// IssueTelegramLinkCodeHandler exactly).
//
// The code is a CREDENTIAL — whoever's PSID/IGSID redeems it points this person's notifications at
// their Facebook/Instagram — so it is drawn from a cryptographic RNG. Meta's `ref` parameter allows up
// to 250 characters of URL-safe text; 32 bytes of randomness in base64url is 43, comfortably inside
// that and far beyond guessing.
public sealed class IssueMessengerLinkCodeHandler
{
    private const int CodeBytes = 32;

    private readonly IMessengerLinkCodeRepository _codes;
    private readonly TimeProvider _clock;

    public IssueMessengerLinkCodeHandler(IMessengerLinkCodeRepository codes, TimeProvider clock)
    {
        _codes = codes;
        _clock = clock;
    }

    public async Task<string> HandleAsync(IssueMessengerLinkCodeCommand command, CancellationToken cancellationToken)
    {
        // Hand back the live one if they already have it for this surface — one at a time, same
        // reasoning as Telegram (#2570): a live credential per page view is a pile of live credentials.
        var existing = await _codes
            .FindRedeemableForActorAsync(command.TenantId, command.ActorId, command.Surface, _clock.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            return existing.Code;

        var code = Base64Url(RandomNumberGenerator.GetBytes(CodeBytes));

        var linkCode = MessengerLinkCode.Issue(command.TenantId, command.ActorId, command.Surface, code, _clock.GetUtcNow());

        await _codes.AddAsync(linkCode, cancellationToken).ConfigureAwait(false);
        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return code;
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
