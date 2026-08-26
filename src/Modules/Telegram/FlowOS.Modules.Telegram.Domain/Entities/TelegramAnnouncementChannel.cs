// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Events;
using FlowOS.Modules.Telegram.Domain.ValueObjects;

namespace FlowOS.Modules.Telegram.Domain.Entities;

// A studio-owned group chat, registered to receive the studio's OWN announcements (#4504) — a different
// concept from TelegramIdentityBinding, which points at a PERSON's private chat. Never a row in that
// table carrying a group id: a separate aggregate, its own table.
//
// Registration proves authority up front (in the application handler that calls Register — a host issues
// a TelegramGroupLinkCode from Studio settings, then a group admin redeems it, verified live against
// Telegram). This aggregate itself only records the fact and enforces what happens to it afterwards.
//
// "One group serves at most one tenant" is enforced at two layers: a defensive existence check in the
// application handler ahead of insert (a clean domain error instead of a raw constraint violation), and a
// partial unique index on TelegramChatId WHERE Status = 'Active' at the database (the actual race-safe
// guarantee — mirrors OneActiveTelegramBindingPerPerson in this same module). A revoked row does not block
// re-registering the same chat, which is why there is no Reconnect here: a new Register call is enough.
public sealed class TelegramAnnouncementChannel : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public TelegramAnnouncementChannelId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public long TelegramChatId { get; private set; }
    public string? ChatTitle { get; private set; }
    public TelegramAnnouncementChannelStatus Status { get; private set; }
    public PlatformActorId RegisteredByActorId { get; private set; }
    public DateTimeOffset RegisteredAtUtc { get; private set; }
    public PlatformActorId? RevokedByActorId { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public string? RevocationReason { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private TelegramAnnouncementChannel() { }

    public static TelegramAnnouncementChannel Register(
        TenantId tenantId,
        long telegramChatId,
        string? chatTitle,
        PlatformActorId registeredByActorId,
        DateTimeOffset now)
    {
        var channel = new TelegramAnnouncementChannel
        {
            Id = TelegramAnnouncementChannelId.New(),
            TenantId = tenantId,
            TelegramChatId = telegramChatId,
            ChatTitle = chatTitle,
            Status = TelegramAnnouncementChannelStatus.Active,
            RegisteredByActorId = registeredByActorId,
            RegisteredAtUtc = now,
        };

        channel.AddEvent(new TelegramAnnouncementChannelRegistered(
            tenantId, channel.Id, telegramChatId, registeredByActorId, now));
        return channel;
    }

    // Any host of the tenant may revoke — not only the one who registered it (owner-confirmed default).
    // Idempotent on an already-revoked channel, matching every sibling Revoke() in this module
    // (TelegramIdentityBinding.Revoke) — a double-click or a retried request must succeed harmlessly,
    // not surface a domain error for doing the same thing twice.
    public void Revoke(PlatformActorId revokedByActorId, string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status == TelegramAnnouncementChannelStatus.Revoked)
            return;

        Status = TelegramAnnouncementChannelStatus.Revoked;
        RevokedByActorId = revokedByActorId;
        RevokedAtUtc = now;
        RevocationReason = reason;
        AddEvent(new TelegramAnnouncementChannelRevoked(TenantId, Id, reason, now));
    }

    private void AddEvent(object @event) => _domainEvents.Add(@event);
}
