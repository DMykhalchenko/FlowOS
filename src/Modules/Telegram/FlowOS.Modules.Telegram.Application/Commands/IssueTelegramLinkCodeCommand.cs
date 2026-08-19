// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record IssueTelegramLinkCodeCommand(TenantId TenantId, PlatformActorId ActorId);

// Mints the one-time code a Telegram deep link carries (#2570).
//
// The code is a CREDENTIAL — whoever holds it can point a Telegram account at this person's
// notifications — so it is drawn from a cryptographic RNG, not Guid.NewGuid() and certainly not
// Random. Telegram's start payload allows [A-Za-z0-9_-] and at most 64 characters; 32 bytes of
// randomness in base64url is 43, comfortably inside that and far beyond guessing.
public sealed class IssueTelegramLinkCodeHandler
{
    private const int CodeBytes = 32;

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

        var code = Base64Url(RandomNumberGenerator.GetBytes(CodeBytes));

        var linkCode = TelegramLinkCode.Issue(command.TenantId, command.ActorId, code, _clock.GetUtcNow());

        await _codes.AddAsync(linkCode, cancellationToken).ConfigureAwait(false);
        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return code;
    }

    // Telegram's payload alphabet — '+', '/' and '=' are not in it, so a plain Base64 string would be
    // silently mangled by the link rather than rejected, and the code would simply never match.
    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
