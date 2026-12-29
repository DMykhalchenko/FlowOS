// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Events;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Messenger.Domain.Entities;

// A person's Facebook/Instagram binding.
//
// #3854 confirmed against Meta's own Messenger Platform docs that a real Send-API PSID/IGSID only
// exists once the person has messaged the studio's Page/IG account first — there is no other way to
// acquire one. #3708's OAuth flow fed `CreateActive` below a plain Graph API `GET /me` id, which is NOT
// a PSID, and has been removed. #3858 adds the corrected design docs/architecture/messenger-identity-
// binding.md lays out: a Pending state for an inbound contact FlowOS cannot yet name, and `Activate`
// to name them once a link code correlates the PSID/IGSID to a person — mirroring TelegramIdentityBinding.
// `CreateActive` is kept for whichever caller eventually has a real page-scoped id up front (there is
// none today; see OrphanedHandlerGuardTests.KnownOrphans).
//
// Keyed on the PERSON (PlatformActorId), like Telegram post-ADR-0016 — never on a CRM client.
public sealed class MessengerIdentityBinding : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public MessengerBindingId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public MetaPageId PageId { get; private set; }
    public string PageScopedUserId { get; private set; } = string.Empty;
    public MessengerSurface Surface { get; private set; }
    public PlatformActorId? ActorId { get; private set; }
    public string? DisplayName { get; private set; }
    public string? LocaleCode { get; private set; }
    public MessengerBindingStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ActivatedAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public string? RevocationReason { get; private set; }
    public DateTimeOffset? LastMessageAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private MessengerIdentityBinding() { }

    private MessengerIdentityBinding(
        MessengerBindingId id,
        TenantId tenantId,
        MetaPageId pageId,
        string pageScopedUserId,
        MessengerSurface surface,
        PlatformActorId? actorId,
        string? displayName,
        string? localeCode,
        DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        PageId = pageId;
        PageScopedUserId = pageScopedUserId;
        Surface = surface;
        ActorId = actorId;
        DisplayName = displayName;
        LocaleCode = localeCode;
        CreatedAtUtc = now;
        Status = actorId.HasValue ? MessengerBindingStatus.Active : MessengerBindingStatus.Pending;
        if (actorId.HasValue)
            ActivatedAtUtc = now;
    }

    public static MessengerIdentityBinding CreateActive(
        TenantId tenantId,
        MetaPageId pageId,
        string pageScopedUserId,
        MessengerSurface surface,
        PlatformActorId actorId,
        string? displayName,
        string? localeCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageScopedUserId);

        var now = DateTimeOffset.UtcNow;
        var binding = new MessengerIdentityBinding(
            MessengerBindingId.New(), tenantId, pageId, pageScopedUserId, surface,
            actorId, displayName, localeCode, now);

        binding.AddEvent(new MessengerIdentityBindingActivated(
            tenantId, binding.Id, pageId, actorId, surface, now));
        return binding;
    }

    // The inbound-webhook counterpart to CreateActive (#3858, mirrors TelegramIdentityBinding.CreatePending):
    // a PSID/IGSID FlowOS has never seen, with no way yet to know which person it belongs to.
    public static MessengerIdentityBinding CreatePending(
        TenantId tenantId,
        MetaPageId pageId,
        string pageScopedUserId,
        MessengerSurface surface,
        string? displayName,
        string? localeCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageScopedUserId);

        var now = DateTimeOffset.UtcNow;
        var binding = new MessengerIdentityBinding(
            MessengerBindingId.New(), tenantId, pageId, pageScopedUserId, surface,
            actorId: null, displayName, localeCode, now);

        binding.AddEvent(new MessengerIdentityBindingCreated(tenantId, binding.Id, pageId, surface, now));
        return binding;
    }

    // Pending → Active, once a link code correlates this PSID/IGSID to a FlowOS person (#3858, mirrors
    // TelegramIdentityBinding.Activate).
    public void Activate(PlatformActorId actorId)
    {
        if (Status == MessengerBindingStatus.Active)
            throw new InvalidOperationException("messenger.binding.already_active");

        if (Status == MessengerBindingStatus.Revoked)
            throw new InvalidOperationException("messenger.binding.revoked");

        var now = DateTimeOffset.UtcNow;
        ActorId = actorId;
        Status = MessengerBindingStatus.Active;
        ActivatedAtUtc = now;
        AddEvent(new MessengerIdentityBindingActivated(TenantId, Id, PageId, actorId, Surface, now));
    }

    public void Revoke(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status == MessengerBindingStatus.Revoked)
            return;

        Status = MessengerBindingStatus.Revoked;
        RevokedAtUtc = DateTimeOffset.UtcNow;
        RevocationReason = reason;
        AddEvent(new MessengerIdentityBindingRevoked(TenantId, Id, PageScopedUserId, reason, DateTimeOffset.UtcNow));
    }

    // Re-binding after a disconnect (#3858, mirrors TelegramIdentityBinding.Reconnect exactly, incl.
    // signature — #2570's fix for the same shape of problem: a revoked binding must not be a one-way
    // trap). Takes the ACTOR, not the page-scoped id: the row's natural key (PageScopedUserId) is the
    // webhook's lookup key and does not change on reconnect, but which person it names can (a fresh
    // link code may correlate a different actor than the one it named before revocation). Allow-list,
    // not deny-list (#2591): Revoked and Pending (a returning-but-not-yet-linked contact can reconnect
    // too) may reconnect; Active refuses outright, and any status this switch doesn't recognise —
    // including a future status — is refused by the default arm.
    public void Reconnect(PlatformActorId actorId)
    {
        switch (Status)
        {
            case MessengerBindingStatus.Revoked:
            case MessengerBindingStatus.Pending:
                break;
            case MessengerBindingStatus.Active:
                throw new InvalidOperationException("messenger.binding.already_active");
            default:
                throw new InvalidOperationException("messenger.binding.reconnect_not_allowed");
        }

        var now = DateTimeOffset.UtcNow;
        ActorId = actorId;
        Status = MessengerBindingStatus.Active;
        ActivatedAtUtc = now;
        RevokedAtUtc = null;
        RevocationReason = null;
        AddEvent(new MessengerIdentityBindingActivated(TenantId, Id, PageId, actorId, Surface, now));
    }

    public void UpdateLastMessageSeen()
    {
        LastMessageAtUtc = DateTimeOffset.UtcNow;
    }

    // Meta's standard-messaging window (developers.facebook.com/docs/messenger-platform/send-messages
    // #messaging-types): a person who has messaged the Page in the last 24h can be sent a standard
    // (RESPONSE) message; outside that window nothing reaches them until they write again (#13767). Null
    // LastMessageAtUtc means the person has never written to the Page — outside the window by definition.
    public bool IsWithinMessagingWindow(DateTimeOffset now) =>
        LastMessageAtUtc is not null && now - LastMessageAtUtc.Value < TimeSpan.FromHours(24);

    private void AddEvent(object @event) => _domainEvents.Add(@event);
}
