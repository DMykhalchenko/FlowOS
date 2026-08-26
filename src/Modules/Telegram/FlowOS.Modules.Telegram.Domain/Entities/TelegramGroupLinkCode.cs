// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Domain.Entities;

// The proof that a code holder is BOTH a host of the tenant and an admin of the target group (#4504).
//
// A host, already authenticated in Studio Telegram settings, issues this. The code itself proves nothing
// about the group — that half is checked live against Telegram (getChatMember) at CONSUME time, in the
// application handler, not here. What this entity guarantees is the same thing TelegramLinkCode
// guarantees for a personal binding: possession is the claim, so it must be single-use and short-lived.
// Reuses TelegramLinkCode.Lifetime rather than defining a second constant for the same duration.
public sealed class TelegramGroupLinkCode : ITenantOwned
{
    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public PlatformActorId IssuedByActorId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? ConsumedAtUtc { get; private set; }

    private TelegramGroupLinkCode() { }

    public static TelegramGroupLinkCode Issue(
        TenantId tenantId, PlatformActorId issuedByActorId, string code, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        return new TelegramGroupLinkCode
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            IssuedByActorId = issuedByActorId,
            Code = code,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(TelegramLinkCode.Lifetime),
        };
    }

    // Redeem it, exactly once. A second attempt is refused by the AGGREGATE, not by a check in the
    // caller — the caller is a bot webhook that Telegram will happily deliver twice.
    public PlatformActorId Consume(DateTimeOffset now)
    {
        if (ConsumedAtUtc is not null)
            throw new InvalidOperationException("telegram.group_link_code_already_used");

        if (now > ExpiresAtUtc)
            throw new InvalidOperationException("telegram.group_link_code_expired");

        ConsumedAtUtc = now;
        return IssuedByActorId;
    }

    public bool IsRedeemable(DateTimeOffset now) => ConsumedAtUtc is null && now <= ExpiresAtUtc;
}
