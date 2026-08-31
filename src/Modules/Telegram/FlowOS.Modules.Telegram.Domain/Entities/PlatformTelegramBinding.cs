// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Telegram.Domain.Entities;

// #4823 — the PLATFORM bot's binding, which ADR-0005 specified and deferred: "config is platform-scoped
// (no TenantId) … Identity binding is PlatformActorId-scoped … defined when Telegram feature work begins".
// This is that clause coming due.
//
// WHY IT IS NOT TelegramIdentityBinding. That one is ITenantOwned and unique on (TenantId,
// TelegramUserId) — deliberately, because the same Telegram account may be a client of several studios
// and each relationship is its own. The platform bot has no such relationship to scope: it speaks to a
// PERSON, before and regardless of any studio. Bending the tenant binding to carry "no tenant" would put
// a null in the column its uniqueness and every query depends on. This is the recorded IPlatformOwned
// exception instead (DEC-096).
//
// WHY THE CODE AND THE BINDING ARE ONE AGGREGATE, unlike the tenant flow's TelegramLinkCode /
// TelegramBindingAdoptionCode pair. Those exist because the two sides learn who the person is at
// different moments — the bot has a chat with no name for it, the web has a name with no chat. Here the
// web issues the deep link while the person is SIGNED IN, so the actor is known before the code exists;
// a separate code entity would hold exactly one field the binding does not already have. Splitting it
// would be mirroring the shape of the tenant flow rather than its reason.
public sealed class PlatformTelegramBinding : IPlatformOwned
{
    public Guid Id { get; private set; }

    /// <summary>The person this binding is about — known at issue time, because the web mints the deep
    /// link for whoever is signed in. Never null, which is what lets this be <see cref="IPlatformOwned"/>
    /// rather than a nullable-actor row waiting to be filled in.</summary>
    public PlatformActorId ActorId { get; private set; }

    /// <summary>Carried in the deep link (<c>t.me/&lt;bot&gt;?start=&lt;code&gt;</c>). Possession is the
    /// whole claim, so it is single-use and short-lived — the same rule, and the same lifetime, as
    /// <see cref="TelegramLinkCode"/>.</summary>
    public string Code { get; private set; } = string.Empty;

    public long? TelegramUserId { get; private set; }
    public long? TelegramChatId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? ActivatedAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }

    /// <summary>Active means the deep link was followed and nothing has superseded it: a real Telegram
    /// account is on the other end, the bot has a chat it can answer in, and this is still the account
    /// this person verifies with. Only then can a contact share be attributed to them.</summary>
    public bool IsActive => ActivatedAtUtc is not null && RevokedAtUtc is null;

    private PlatformTelegramBinding() { }

    public static PlatformTelegramBinding Issue(PlatformActorId actorId, string code, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        return new PlatformTelegramBinding
        {
            Id = Guid.NewGuid(),
            ActorId = actorId,
            Code = code,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(TelegramLinkCode.Lifetime),
        };
    }

    /// <summary>The deep link was followed. Refused by the AGGREGATE rather than by the caller, for the
    /// same reason <see cref="TelegramBindingAdoptionCode.Consume"/> gives: Telegram redelivers webhooks,
    /// and a person can tap a link twice.</summary>
    public void Activate(long telegramUserId, long telegramChatId, DateTimeOffset now)
    {
        if (RevokedAtUtc is not null)
            throw new InvalidOperationException("telegram.platform_binding.revoked");

        if (ActivatedAtUtc is not null)
            throw new InvalidOperationException("telegram.platform_binding.already_active");

        if (now > ExpiresAtUtc)
            throw new InvalidOperationException("telegram.platform_binding.expired");

        TelegramUserId = telegramUserId;
        TelegramChatId = telegramChatId;
        ActivatedAtUtc = now;
    }

    /// <summary>Superseded — this Telegram account is no longer the one this person verifies with.
    /// </summary>
    /// <remarks>
    /// Without this, EVERY Telegram account a person ever bound keeps indefinite power over their
    /// account: a contact share resolves by Telegram account, and confirming REPLACES the stored number,
    /// so an account they stopped using — or one someone else retains — could silently change their
    /// verified phone months later. Activating a new binding revokes the person's older ones, which is
    /// what makes "the account you verify with" singular rather than cumulative.
    ///
    /// Idempotent: revoking twice is not an error, because the caller revokes a set and must not have to
    /// reason about which members of it were already revoked.
    /// </remarks>
    public void Revoke(DateTimeOffset now) => RevokedAtUtc ??= now;
}
