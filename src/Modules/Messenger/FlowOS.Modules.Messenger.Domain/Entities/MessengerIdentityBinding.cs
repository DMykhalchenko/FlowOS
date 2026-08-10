using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Events;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Messenger.Domain.Entities;

// A person's Facebook/Instagram binding.
//
// #3854 correction: this used to say "OAuth-initiated only (owner decision, 2026-08-06) — no Pending
// state, no link-code flow, no organic-inbound-first case to correlate later." That rested on a
// technically unachievable premise. Meta's own Messenger Platform docs confirm a real Send-API
// PSID/IGSID only exists once the person has messaged the studio's Page/IG account first — there is no
// other way to acquire one. `CreateActive` below therefore has no legitimate caller today: the OAuth
// flow that used to call it (#3708's `CompleteMessengerPersonConnectHandler`) fed it a plain Graph API
// `GET /me` id, which is NOT a PSID, and has been removed. The method itself is still correct — "create
// an Active binding given a real page-scoped id" — for whichever caller eventually has one. See
// docs/architecture/messenger-identity-binding.md for the corrected design (Pending + link-code,
// mirroring TelegramIdentityBinding below) and its follow-up Feature issue.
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
    public PlatformActorId ActorId { get; private set; }
    public string? DisplayName { get; private set; }
    public string? LocaleCode { get; private set; }
    public MessengerBindingStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ActivatedAtUtc { get; private set; }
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
        PlatformActorId actorId,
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
        Status = MessengerBindingStatus.Active;
        CreatedAtUtc = now;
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

    public void Revoke(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status == MessengerBindingStatus.Revoked)
            return;

        Status = MessengerBindingStatus.Revoked;
        RevokedAtUtc = DateTimeOffset.UtcNow;
        RevocationReason = reason;
        AddEvent(new MessengerIdentityBindingRevoked(TenantId, Id, ActorId, reason, DateTimeOffset.UtcNow));
    }

    // Re-binding after a disconnect (mirrors TelegramIdentityBinding.Reconnect, #2570's fix for
    // the same shape of problem — a revoked binding must not be a one-way trap). Allow-list, not
    // deny-list (#2591): only Revoked may reconnect; Active refuses outright, and any status this
    // switch doesn't recognise — including a future status — is refused by the default arm.
    public void Reconnect(string pageScopedUserId, string? displayName, string? localeCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageScopedUserId);

        switch (Status)
        {
            case MessengerBindingStatus.Revoked:
                break;
            case MessengerBindingStatus.Active:
                throw new InvalidOperationException("messenger.binding.already_active");
            default:
                throw new InvalidOperationException("messenger.binding.reconnect_not_allowed");
        }

        var now = DateTimeOffset.UtcNow;
        PageScopedUserId = pageScopedUserId;
        DisplayName = displayName;
        LocaleCode = localeCode;
        Status = MessengerBindingStatus.Active;
        ActivatedAtUtc = now;
        RevokedAtUtc = null;
        RevocationReason = null;
        AddEvent(new MessengerIdentityBindingActivated(TenantId, Id, PageId, ActorId, Surface, now));
    }

    public void UpdateLastMessageSeen()
    {
        LastMessageAtUtc = DateTimeOffset.UtcNow;
    }

    private void AddEvent(object @event) => _domainEvents.Add(@event);
}
