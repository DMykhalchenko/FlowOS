// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Domain.Entities;

// The reverse of TelegramLinkCode (#4514): there the WEB issues a code and the BOT consumes it, proving
// which person is behind a Telegram account that already has one. Here the BOT issues the code — on a
// bare /start it has a reachable chat but no name for it — and the WEB consumes it, naming the exact
// Pending binding the signed-in person means. Possession is still the whole claim, so the same
// single-use/short-lived/tenant-scoped shape applies (reuses TelegramLinkCode.Lifetime rather than a
// second constant for the same duration).
//
// Deliberately keyed to a TELEGRAM ACCOUNT (TelegramUserId), not to a specific TelegramIdentityBinding
// row id: the binding is looked up by (tenant, telegram_user_id) at consume time, the same natural key
// BindTelegramIdentityHandler already uses.
public sealed class TelegramBindingAdoptionCode : ITenantOwned
{
    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public long TelegramUserId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? ConsumedAtUtc { get; private set; }

    private TelegramBindingAdoptionCode() { }

    public static TelegramBindingAdoptionCode Issue(
        TenantId tenantId, long telegramUserId, string code, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        return new TelegramBindingAdoptionCode
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            TelegramUserId = telegramUserId,
            Code = code,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(TelegramLinkCode.Lifetime),
        };
    }

    // Redeem it, exactly once. A second attempt is refused by the AGGREGATE, not by a check in the
    // caller — this runs behind a Blazor circuit action, and a person who double-clicks Confirm (or has
    // two tabs open) must not adopt the same binding twice.
    public long Consume(DateTimeOffset now)
    {
        if (ConsumedAtUtc is not null)
            throw new InvalidOperationException("telegram.binding_adoption_code.already_used");

        if (now > ExpiresAtUtc)
            throw new InvalidOperationException("telegram.binding_adoption_code.expired");

        ConsumedAtUtc = now;
        return TelegramUserId;
    }

    public bool IsRedeemable(DateTimeOffset now) => ConsumedAtUtc is null && now <= ExpiresAtUtc;
}
