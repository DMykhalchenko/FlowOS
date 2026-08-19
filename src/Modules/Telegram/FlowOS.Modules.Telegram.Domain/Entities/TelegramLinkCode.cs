// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Domain.Entities;

// The proof of WHO is connecting (#2570, owner ruling 2026-07-13: a stored one-time code, not a signed
// stateless token).
//
// A Telegram deep link carries a payload, and that payload is the only thing standing between "this
// person connected their own Telegram" and "somebody else's Telegram now receives this person's
// notifications". It is therefore a credential, and it is treated as one:
//
//   · SINGLE USE — consumed on first redemption. A link that leaks after it has been used is inert.
//     A stateless signed token cannot promise this without storage, which is exactly why the owner
//     chose the table over the cheaper HMAC.
//   · SHORT LIVED — an unused code expires, so a link that leaks BEFORE use has a small window.
//   · TENANT SCOPED — a code is redeemable only inside the tenant that issued it.
//
// It says nothing about who may hold it: possession IS the claim. That is why it must die on use.
public sealed class TelegramLinkCode : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }

    // The PERSON the code speaks for — whoever redeems it will receive that person's notifications.
    // It named their CRM client until #2671, which is why a teacher, having none, could not connect at all.
    public PlatformActorId ActorId { get; private set; }

    public string Code { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? ConsumedAtUtc { get; private set; }

    private TelegramLinkCode() { }

    public static TelegramLinkCode Issue(TenantId tenantId, PlatformActorId actorId, string code, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        return new TelegramLinkCode
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ActorId = actorId,
            Code = code,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(Lifetime),
        };
    }

    // Redeem it, exactly once. A second attempt is refused by the AGGREGATE, not by a check in the
    // caller — the caller is a bot webhook that Telegram will happily deliver twice.
    public PlatformActorId Consume(DateTimeOffset now)
    {
        if (ConsumedAtUtc is not null)
            throw new InvalidOperationException("telegram.link_code_already_used");

        if (now > ExpiresAtUtc)
            throw new InvalidOperationException("telegram.link_code_expired");

        ConsumedAtUtc = now;
        return ActorId;
    }

    public bool IsRedeemable(DateTimeOffset now) => ConsumedAtUtc is null && now <= ExpiresAtUtc;
}
