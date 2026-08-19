// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.MiniApp;

public interface IJwtTokenService
{
    /// <summary>
    /// Issues the Mini App's session token.
    /// </summary>
    /// <param name="actorId">
    /// #3016 — the bound FlowOS actor, and <c>null</c> when this Telegram account is not linked.
    /// Every read in the app keys off <see cref="PlatformActorId"/>, so before this parameter existed the
    /// token could not address its own person's data even for a fully linked binding: the handler
    /// computed <c>isLinked</c> and then threw the actor away. It is a parameter rather than something
    /// derived inside the issuer on purpose — only the caller has looked at the binding's status, and
    /// <c>null</c> here is the whole reason an unlinked token cannot become a key to anything.
    /// </param>
    string IssueMiniAppToken(
        TenantId tenantId,
        long telegramUserId,
        string? firstName,
        string? languageCode,
        PlatformActorId? actorId);
}
