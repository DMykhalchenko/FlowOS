// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Messenger.Domain.Entities;

// The proof of WHO is connecting (#3858, mirrors TelegramLinkCode exactly).
//
// An m.me/ig.me deep link carries a `ref` parameter, and that parameter is the only thing standing
// between "this person's own Facebook/Instagram now receives their notifications" and "somebody else's
// does". It is therefore a credential, and it is treated as one:
//
//   · SINGLE USE — consumed on first redemption. A link that leaks after it has been used is inert.
//   · SHORT LIVED — an unused code expires, so a link that leaks BEFORE use has a small window.
//   · TENANT SCOPED — a code is redeemable only inside the tenant that issued it.
//
// It says nothing about who may hold it: possession IS the claim. That is why it must die on use.
//
// Scoped per Surface, not just per actor: the same person's Facebook and Instagram PSIDs for the same
// studio are genuinely separate identities (see MessengerIdentityBinding's own per-surface uniqueness).
public sealed class MessengerLinkCode : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }

    // The PERSON the code speaks for — whoever's PSID/IGSID redeems it will receive that person's
    // notifications.
    public PlatformActorId ActorId { get; private set; }

    public MessengerSurface Surface { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public DateTimeOffset IssuedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? ConsumedAtUtc { get; private set; }

    private MessengerLinkCode() { }

    public static MessengerLinkCode Issue(
        TenantId tenantId, PlatformActorId actorId, MessengerSurface surface, string code, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        return new MessengerLinkCode
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ActorId = actorId,
            Surface = surface,
            Code = code,
            IssuedAtUtc = now,
            ExpiresAtUtc = now.Add(Lifetime),
        };
    }

    // Redeem it, exactly once. A second attempt is refused by the AGGREGATE, not by a check in the
    // caller — the caller is an inbound webhook that Meta will happily deliver twice.
    public PlatformActorId Consume(DateTimeOffset now)
    {
        if (ConsumedAtUtc is not null)
            throw new InvalidOperationException("messenger.link_code_already_used");

        if (now > ExpiresAtUtc)
            throw new InvalidOperationException("messenger.link_code_expired");

        ConsumedAtUtc = now;
        return ActorId;
    }

    public bool IsRedeemable(DateTimeOffset now) => ConsumedAtUtc is null && now <= ExpiresAtUtc;
}
