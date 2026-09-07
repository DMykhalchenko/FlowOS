// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Ports;

/// #4823 / DEC-101 — the platform bot's bindings. Every method here is deliberately WITHOUT a
/// <c>TenantId</c>: this binding belongs to a person, not a studio (ADR-0005). A signature that grows one
/// has not been extended — it has been turned back into <c>ITelegramIdentityBindingRepository</c>.
public interface IPlatformTelegramBindingRepository
{
    Task AddAsync(PlatformTelegramBinding binding, CancellationToken cancellationToken);

    /// <summary>The pending binding a deep link names. Null when the code is unknown.</summary>
    Task<PlatformTelegramBinding?> FindByCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>Which person is behind this Telegram account — the lookup every contact share makes.
    /// Returns the most recently activated binding: a person may verify again later, and the newest
    /// activation is the one that describes the account as it is now.</summary>
    Task<PlatformTelegramBinding?> FindActiveByTelegramUserIdAsync(long telegramUserId, CancellationToken cancellationToken);

    /// <summary>Every binding this person currently verifies with, newest activation first. Plural, and
    /// read as a set, because activating a new one must supersede ALL the older ones — a single "find the
    /// newest" would leave the rest able to change the account's verified phone (found in review of
    /// #4823). The ORDER is guaranteed since #5292, for the callers that take the first row to deliver a
    /// code to rather than to revoke.</summary>
    Task<IReadOnlyList<PlatformTelegramBinding>> ListActiveByActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>Whether this person has ANY active binding — the existence question a caller that never
    /// looks at which account or when (#5319: a settings row deciding what to say) should ask instead of
    /// <see cref="ListActiveByActorAsync"/>, which fetches and orders every row to answer the same
    /// boolean.</summary>
    Task<bool> HasActiveBindingAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
